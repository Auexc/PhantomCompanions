using System;
using System.Reflection;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.ID;

namespace PhantomCompanions
{
    public static partial class Squad
    {
        private sealed class Ally
        {
            public Player Body, Previous;
            public int Number, Slot, Chest = -1, Blocked;
            public string Mode = "跟随";
            public Vector2 Anchor, Aim;
            public bool Attack;
            public bool AwaitingRespawn;
            public Item Starter = new Item();
        }

        private static readonly Ally[] allies = new Ally[3];
        private static readonly Color[] colors = { Color.CadetBlue, Color.MediumPurple, Color.IndianRed };
        private static Player owner;
        private static object world;
        private static bool bookPressed, panelBookPressed;

        private static void Say(string text) { Main.NewText("【幻影伙伴】" + text, 120, 220, 235); }
        private static string Name(int index) { return "幻影" + (index + 1); }
        private static Ally Find(Player player)
        {
            foreach (Ally a in allies) if (a != null && a.Body == player) return a;
            return null;
        }
        public static bool Owns(Player p) { return Find(p) != null; }

        private static int ChestFor(int number)
        {
            for (int i = 0; i < Main.chest.Length; i++)
                if (Main.chest[i] != null && Main.chest[i].name == Name(number)) return i;
            return -1;
        }

        private static void Spawn(int i)
        {
            if (allies[i] != null) { Say(Name(i) + "已在队伍中。"); return; }
            int slot = Main.maxPlayers - 1;
            while (slot >= 0 && (slot == Main.myPlayer || Main.player[slot].active)) slot--;
            if (slot < 0) { Say("没有空闲玩家位置。"); return; }
            Player p = new Player();
            p.whoAmI = slot;
            p.name = Name(i);
            p.active = true;
            p.direction = owner.direction == 0 ? 1 : owner.direction;
            p.hair = 10 + i * 7;
            p.hairColor = colors[i];
            p.shirtColor = colors[i];
            p.statLife = p.statLifeMax = p.statLifeMax2 = Math.Max(1, owner.statLifeMax2);
            p.statMana = p.statManaMax = p.statManaMax2 = Math.Max(20, owner.statManaMax);
            p.Center = owner.Center;
            p.fallStart = (int)(p.position.Y / 16);
            p.immune = true;
            p.immuneTime = 90;
            p.team = owner.team;
            Ally a = new Ally { Body = p, Previous = Main.player[slot], Slot = slot, Number = i, Chest = ChestFor(i), Anchor = p.Center };
            a.Starter.SetDefaults(ItemID.CopperBroadsword);
            allies[i] = a;
            Main.player[slot] = p;
            Equip(a);
            Say(p.name + "已加入，当前战术为跟随。");
        }

        private static void Release(int i)
        {
            Ally a = allies[i];
            if (a == null) return;
            allies[i] = null;
            if (Main.player[a.Slot] != a.Body) return;
            // Retire projectiles before another player can claim this slot.
            for (int j = 0; j < Main.maxProjectiles; j++)
            {
                Projectile p = Main.projectile[j];
                if (p != null && p.active && p.owner == a.Slot) p.active = false;
            }
            a.Body.active = false;
            Main.player[a.Slot] = a.Previous;
        }
        public static void Leave()
        {
            if (owner == null) return;
            ClosePanel();
            SavePacks();
            ClearPacks();
            for (int i = 0; i < allies.Length; i++) Release(i);
            owner = null;
            world = null;
            bookPressed = false;
            panelBookPressed = false;
        }

        private static bool Weapon(Item item)
        {
            return item != null && !item.IsAir && item.damage > 0 && item.useStyle > 0 && !item.consumable &&
                item.ammo == 0 && item.pick == 0 && item.axe == 0 && item.hammer == 0 &&
                item.createTile < 0 && item.createWall < 0 && item.fishingPole == 0;
        }

        // Display and combat mirror the same storage edited by the panel.
        private static void Mirror(ref Item slot, Item source)
        {
            if (source == null || source.IsAir)
            {
                if (!slot.IsAir) slot = new Item();
            }
            else if (slot.type != source.type || slot.prefix != source.prefix)
                slot = source.Clone();
        }
        private static void Equip(Ally a)
        {
            Item[] items = Gear(a);
            Player p = a.Body;
            for (int i = 0; i < 8; i++)
            {
                Item it = items == null ? null : items[i+1];
                bool valid = it != null && !it.IsAir && (i == 0 ? it.headSlot >= 0 : i == 1 ? it.bodySlot >= 0 : i == 2 ? it.legSlot >= 0 : it.accessory);
                Mirror(ref p.armor[i], valid ? it : null);
            }
            // Vanilla consumes these same stacks from the companion's inventory.
            for (int i = 9; i < Math.Min(PackSize, items.Length); i++)
            {
                int slot = i == 9 ? 54 : i - 9;
                if (SupplyCount(items[i]) > 0 && (i != 9 || items[i].ammo > 0)) p.inventory[slot] = items[i];
                else if (!p.inventory[slot].IsAir) p.inventory[slot] = new Item();
            }
            if (p.inventory[0] != a.Starter && Array.IndexOf(items, p.inventory[0]) < 0)
            {
                p.channel = false;
                p.itemAnimation = p.itemTime = 0;
            }
            if (p.itemAnimation == 0 && p.itemTime == 0) SelectWeapon(a, items, false);
        }

        private delegate void ManaUsage(Player player, Item weapon, out bool skip, out int cost, out bool free);
        private static readonly ManaUsage manaUsage = (ManaUsage)Delegate.CreateDelegate(typeof(ManaUsage),
            typeof(Player).GetMethod("GetItemManaUsageDetails", BindingFlags.NonPublic | BindingFlags.Instance));

        private static int ManaNeeded(Player player, Item weapon)
        {
            if (weapon.mana <= 0) return 0;
            bool skip, free;
            int cost;
            manaUsage(player, weapon, out skip, out cost, out free);
            return skip ? 0 : (int)(cost * player.manaCost);
        }

        private static bool SelectWeapon(Ally a, Item[] items, bool combat)
        {
            Player p = a.Body;
            Item ready = a.Starter, withPotion = null;
            int readyDamage = -1, potionDamage = -1, potionCost = 0;
            int manaAfterPotion = -1;
            for (int i = 0; i < Math.Min(PackSize, items.Length); i = i == 0 ? 10 : i + 1)
            {
                Item candidate = items[i];
                if (!Weapon(candidate) || !p.HasAmmo(candidate, true)) continue;
                int damage = p.GetWeaponDamage(candidate);
                int cost = ManaNeeded(p, candidate);
                if (cost <= p.statMana)
                {
                    if (damage <= readyDamage) continue;
                    ready = candidate;
                    readyDamage = damage;
                }
                else if (combat && p.manaPotionDelay <= 0 && damage > potionDamage)
                {
                    if (manaAfterPotion < 0)
                    {
                        Item potion = p.QuickMana_GetItemToUse();
                        manaAfterPotion = Math.Min(p.statManaMax2, p.statMana + (potion == null ? 0 : potion.healMana));
                    }
                    if (cost > manaAfterPotion) continue;
                    withPotion = candidate;
                    potionDamage = damage;
                    potionCost = cost;
                }
            }
            bool drink = withPotion != null && (potionDamage > readyDamage ||
                (potionDamage == readyDamage && withPotion == items[0]));
            Item desired = drink ? withPotion : ready;
            if (p.itemAnimation > 0 || p.itemTime > 0)
                return p.inventory[0] == desired;
            if (drink)
            {
                using (new AimContext(a)) p.QuickMana();
                if (p.statMana < potionCost) desired = ready;
            }
            p.inventory[0] = desired;
            return true;
        }
        private static NPC Target(Ally a)
        {
            Player p = a.Body;
            NPC best = null;
            float radius = a.Mode == "进攻" ? 700f : a.Mode == "驻守" ? 400f : 460f;
            float bestSq = radius * radius;
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC n = Main.npc[i];
                if (n == null || !n.active || n.friendly || !n.CanBeChasedBy(p)) continue;
                float d = p.DistanceSQ(n.Center);
                if (d >= bestSq || (a.Mode == "驻守" && Vector2.DistanceSquared(n.Center, a.Anchor) > 400 * 400)) continue;
                if (!Collision.CanHitLine(p.position, p.width, p.height, n.position, n.width, n.height)) continue;
                best = n;
                bestSq = d;
            }
            return best;
        }
        private static void Recall(Ally a)
        {
            a.Body.Center = owner.Center;
            a.Body.velocity = Vector2.Zero;
            a.Body.fallStart = (int)(a.Body.position.Y / 16);
            a.Blocked = 0;
        }
        private static void Think(Ally a)
        {
            Player p = a.Body;
            if (Main.player[a.Slot] != p || !p.active)
            {
                Say(Name(a.Number) + "已离队，可重新召唤。");
                Release(a.Number);
                return;
            }
            if (a.AwaitingRespawn || p.dead || p.statLife <= 0)
            {
                if (!a.AwaitingRespawn) BeginRespawn(p);
                else if (p.respawnTimer <= 0) Revive(a);
                return;
            }
            if (Main.GameUpdateCount % 120 == 0 && (a.Chest < 0 || Main.chest[a.Chest] == null || Main.chest[a.Chest].name != Name(a.Number)))
                a.Chest = ChestFor(a.Number);
            if (Main.GameUpdateCount % 20 == 0) Equip(a);
            if (p.statLife <= p.statLifeMax2 / 2 && p.potionDelay <= 0)
                using (new AimContext(a)) p.QuickHeal();
            NPC target = Target(a);
            bool weaponReady = target == null || SelectWeapon(a, Gear(a), true);
            bool ranged = p.inventory[0].shoot > 0;
            Vector2 goal = a.Mode == "驻守" ? a.Anchor : owner.Center - new Vector2(owner.direction * (48 + 30 * a.Number), 0);
            if (target != null && a.Mode != "驻守") goal = target.Center;
            float delta = goal.X - p.Center.X;
            float stop = target != null && a.Mode != "驻守" ? (ranged ? 175f : 16f) : 18f;
            p.controlLeft = delta < -stop;
            p.controlRight = delta > stop;
            bool moving = p.controlLeft || p.controlRight;
            bool grounded = Math.Abs(p.velocity.Y) < 0.05f;
            a.Blocked = moving && Math.Abs(p.velocity.X) < 0.3f ? a.Blocked + 1 : 0;
            p.controlJump = grounded && moving && (a.Blocked > 4 || goal.Y < p.Center.Y - 28f);
            p.controlDown = goal.Y > p.Center.Y + 60f && Math.Abs(delta) < 80f;
            if (a.Mode != "驻守" && (p.Distance(owner.Center) > 1000f || a.Blocked > 150)) Recall(a);
            a.Attack = target != null && weaponReady && (ranged || p.Distance(target.Center) < 55 + Math.Max(target.width, target.height) * 0.5f);
            if (target != null) a.Aim = target.Center;
            if (a.Attack) p.direction = a.Aim.X >= p.Center.X ? 1 : -1;
            p.controlUseItem = a.Attack;
        }
        public static void Update()
        {
            if (owner != Main.LocalPlayer || world != Main.ActiveWorldFileData)
            {
                Leave();
                owner = Main.LocalPlayer;
                world = Main.ActiveWorldFileData;
                LoadPacks();
                Say("输入 /ph summon 召唤队友，/ph gear 打开伙伴装备。");
            }
            if (owner == null || !owner.active) return;
            AttachPanel();
            if (Main.GameUpdateCount % 300 == 0) SavePacks();
            ReadBook();
            foreach (Ally a in allies) if (a != null) Think(a);
        }

        private static void ReadBook()
        {
            bool alt = Main.keyState.IsKeyDown(Keys.LeftAlt) || Main.keyState.IsKeyDown(Keys.RightAlt);
            bool panelClick = alt && Main.mouseLeft;
            bool open = panelClick && !panelBookPressed;
            panelBookPressed = panelClick;
            bool pressed = Main.mouseRight && alt;
            bool first = pressed && !bookPressed;
            bookPressed = pressed;
            if (open && opened < 0 && !owner.dead && !Main.drawingPlayerChat && !Main.playerInventory && !owner.mouseInterface && owner.HeldItem.type == ItemID.SpellTome)
            {
                OpenPanel(0);
                return;
            }
            if (!first || owner.dead || Main.playerInventory || Main.drawingPlayerChat || Main.ingameOptionsWindow || owner.mouseInterface) return;
            if (owner.HeldItem.type == ItemID.Book)
            {
                int free = Array.FindIndex(allies, a => a == null);
                if (free >= 0) Spawn(free); else Say("三名伙伴均已召唤。输入 /ph dismiss 编号 可解散。");
            }
            else if (owner.HeldItem.type == ItemID.SpellTome)
            {
                Ally firstAlly = Array.Find(allies, a => a != null);
                if (firstAlly == null) { Say("请先用书（149）召唤伙伴。"); return; }
                string mode = firstAlly.Mode == "跟随" ? "驻守" : firstAlly.Mode == "驻守" ? "进攻" : "跟随";
                foreach (Ally a in allies) if (a != null) { a.Mode = mode; a.Anchor = a.Body.Center; }
                Say("全队战术：" + mode);
            }
        }

        private struct AimContext : IDisposable
        {
            private readonly int original, x, y, tx, ty;
            private readonly bool left, right, lr, rr;

            public AimContext(Ally a)
            {
                original = Main.myPlayer; x = Main.mouseX; y = Main.mouseY;
                tx = Player.tileTargetX; ty = Player.tileTargetY;
                left = Main.mouseLeft; right = Main.mouseRight;
                lr = Main.mouseLeftRelease; rr = Main.mouseRightRelease;
                Main.myPlayer = a.Slot;
                Main.mouseX = (int)(a.Aim.X - Main.screenPosition.X);
                Main.mouseY = (int)(a.Aim.Y - Main.screenPosition.Y);
                Main.mouseLeft = a.Attack;
                Main.mouseLeftRelease = !a.Attack;
                Main.mouseRight = false;
                Main.mouseRightRelease = true;
                Player.tileTargetX = (int)(a.Aim.X / 16);
                Player.tileTargetY = (int)(a.Aim.Y / 16);
            }
            public void Dispose()
            {
                Main.myPlayer = original;
                Main.mouseX = x; Main.mouseY = y;
                Main.mouseLeft = left; Main.mouseRight = right;
                Main.mouseLeftRelease = lr; Main.mouseRightRelease = rr;
                Player.tileTargetX = tx; Player.tileTargetY = ty;
            }
        }

        public static bool UseWeapon(Player p)
        {
            Ally a = Find(p);
            if (a == null) return false;
            using (new AimContext(a))
            {
                p.controlUseItem = a.Attack;
                if (p.itemAnimation == 0) p.releaseUseItem = true;
                p.ItemCheck();
            }
            return true;
        }

        public static void UpdateOwnedProjectile(Projectile shot, int index)
        {
            Ally a = Find(Main.player[shot.owner]);
            using (new AimContext(a)) shot.Update(index);
        }

        private static readonly Func<Player,bool,int> nativeRespawnTime =
            (Func<Player,bool,int>)Delegate.CreateDelegate(typeof(Func<Player,bool,int>),
                typeof(Player).GetMethod("GetRespawnTime",BindingFlags.NonPublic|BindingFlags.Instance));
        private static readonly Action<Projectile,Rectangle> nativeEnemyHit =
            (Action<Projectile,Rectangle>)Delegate.CreateDelegate(typeof(Action<Projectile,Rectangle>),
                typeof(Projectile).GetMethod("Damage_EVP",BindingFlags.NonPublic|BindingFlags.Instance));

        public static bool BeginRespawn(Player p)
        {
            Ally a = Find(p);
            if (a == null) return false;
            if (a.AwaitingRespawn) return true;
            a.AwaitingRespawn = true;
            a.Attack = false;
            p.dead = true;
            p.deadTime = 0;
            p.statLife = 0;
            p.respawnTimer = nativeRespawnTime(p,false);
            p.controlUseItem = p.channel = false;
            p.itemAnimation = p.itemTime = 0;
            p.lifeRegenTime = p.lifeRegenCount = 0;
            for (int i=0; i<Main.maxProjectiles; i++)
                if (Main.projectile[i].active && Main.projectile[i].owner == a.Slot) Main.projectile[i].active=false;
            Say(Name(a.Number)+"已倒下，将在 "+((p.respawnTimer+59)/60)+" 秒后复活。");
            return true;
        }

        private static void Revive(Ally a)
        {
            Player p = a.Body;
            p.statLifeMax = p.statLifeMax2 = Math.Max(1,owner.statLifeMax2);
            p.statLife = p.spawnMax ? p.statLifeMax2 : Math.Min(p.statLifeMax2,Math.Max(100,p.statLifeMax2/2));
            if (p.spawnMax) p.statMana = p.statManaMax2;
            p.dead = p.ghost = false;
            p.deadTime = 0;
            p.breath = p.breathMax;
            p.immune = true;
            p.immuneTime = 180;
            Array.Clear(p.hurtCooldowns,0,p.hurtCooldowns.Length);
            a.AwaitingRespawn = false;
            Recall(a);
            if (owner.dead)
            {
                p.Bottom = new Vector2(Main.spawnTileX*16+8,Main.spawnTileY*16);
                p.fallStart = (int)(p.position.Y/16);
            }
            a.Anchor = p.Center;
            Equip(a);
            Say(Name(a.Number)+"已复活。");
        }

        public static void EnemyProjectileHits(Projectile shot, Rectangle hitbox)
        {
            foreach (Ally a in allies)
            {
                if (!shot.active || shot.penetrate == 0 || shot.damage <= 0) break;
                if (a == null || a.AwaitingRespawn || !a.Body.active || a.Body.dead) continue;
                using (new AimContext(a)) nativeEnemyHit(shot,hitbox);
            }
        }

        public static bool Command(string text)
        {
            if (String.IsNullOrWhiteSpace(text)) return false;
            string[] words = text.Trim().ToLowerInvariant().Split(new char[] {' ', '\t', '　'}, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || (words[0] != "/ph" && words[0] != "/幻影")) return false;
            if (owner == null || !owner.active) return true;
            string cmd = words.Length > 1 ? words[1] : "help";
            int index = 1;
            if (words.Length > 3 || (words.Length == 3 && (!Int32.TryParse(words[2], out index) || index < 1 || index > allies.Length)))
            { Say("用法：/ph 指令 [1–3]"); return true; }
            index--;
            Ally a = allies[index];
            switch (cmd)
            {
                case "gear": case "装备": OpenPanel(index); break;
                case "kit": case "领书":
                    var source = new Terraria.DataStructures.EntitySource_Parent(owner);
                    owner.QuickSpawnItem(source, ItemID.Book, 1);
                    owner.QuickSpawnItem(source, ItemID.SpellTome, 1);
                    Say("已发放两本书。手持并按 Alt + 鼠标右键使用。"); break;
                case "summon": case "召唤": Spawn(index); break;
                case "bind": case "绑定":
                    int chest = owner.chest;
                    if (chest < 0 || chest >= Main.chest.Length || Main.chest[chest] == null) { Say("请先打开要作为装备箱的普通箱子。"); break; }
                    int previous = ChestFor(index);
                    if (previous >= 0 && previous != chest) { Say("已有同名装备箱。请先在原版箱子界面给旧箱改名。"); break; }
                    Main.chest[chest].name = Name(index);
                    if (a != null) { a.Chest = chest; Equip(a); }
                    Say("已绑定" + Name(index) + "。首行依次放武器、头盔、胸甲、护腿、五件饰品、弹药。"); break;
                case "dismiss": case "解散":
                    if (a != null) { Release(index); Say(Name(index) + "已解散。"); } else Say("该伙伴未召唤。");
                    break;
                case "follow": case "跟随": case "guard": case "驻守": case "attack": case "进攻": case "recall": case "召回":
                    if (a == null) { Say("请先召唤" + Name(index) + "。"); break; }
                    if (cmd == "recall" || cmd == "召回") Recall(a);
                    a.Mode = cmd == "guard" || cmd == "驻守" ? "驻守" : cmd == "attack" || cmd == "进攻" ? "进攻" : "跟随";
                    a.Anchor = a.Body.Center;
                    Say(Name(index) + "：" + a.Mode); break;
                default:
                    Say("/ph summon 1 召唤；follow 跟随；guard 驻守；attack 进攻；recall 召回；dismiss 解散。");
                    Say("/ph gear [1–3] 打开装备面板；手持魔法书按 Alt + 左键可打开幻影1。");
                    break;
            }
            return true;
        }
    }
}
