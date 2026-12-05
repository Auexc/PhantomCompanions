using System;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework;
using Terraria;

namespace VanillaCompanionLoader
{
    // The patched client also runs when the optional mod folder is removed.
    public static class Hooks
    {
        private static bool initialized;
        private static Action world, menu;
        private static Func<string, bool> command;
        private static Func<Player, bool> use, owns;
        private static Action<Projectile, int> updateShot;
        private static Action<Projectile,Rectangle> enemyHits;
        private static Func<Player,bool> down;
        [ThreadStatic]
        private static int? pickupPlayer;

        // A weapon may create world items while the companion is acting as Main.myPlayer.
        public static int PickupPlayer() { return pickupPlayer ?? Main.myPlayer; }

        private static T Bind<T>(Type type, string method) where T : class
        {
            return (T)(object)Delegate.CreateDelegate(typeof(T), type.GetMethod(method));
        }

        private static void Initialize()
        {
            if (initialized) return;
            initialized = true;
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Mods", "PhantomCompanions", "PhantomCompanions.dll");
            if (!File.Exists(path)) return;
            try
            {
                Type plugin = Assembly.LoadFrom(path).GetType("PhantomCompanions.Squad", true);
                menu = Bind<Action>(plugin, "Leave");
                command = Bind<Func<string, bool>>(plugin, "Command");
                use = Bind<Func<Player, bool>>(plugin, "UseWeapon");
                owns = Bind<Func<Player, bool>>(plugin, "Owns");
                updateShot = Bind<Action<Projectile,int>>(plugin, "UpdateOwnedProjectile");
                enemyHits = Bind<Action<Projectile,Rectangle>>(plugin, "EnemyProjectileHits");
                down = Bind<Func<Player,bool>>(plugin, "BeginRespawn");
                world = Bind<Action>(plugin, "Update");
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Fail(Exception ex)
        {
            try { if (menu != null) menu(); } catch { }
            world = menu = null;
            command = null;
            use = owns = null;
            updateShot = null;
            enemyHits = null;
            down = null;
            try
            {
                File.AppendAllText(Path.Combine(Main.SavePath, "PhantomCompanions-error.log"), DateTime.Now + " " + ex + Environment.NewLine);
                if (!Main.gameMenu) Main.NewText("幻影伙伴已停止，请查看 PhantomCompanions-error.log。", 255, 120, 100);
            }
            catch { }
        }

        public static void World()
        {
            Initialize();
            try { if (world != null && !Main.gameMenu && Main.netMode == 0) world(); } catch (Exception ex) { Fail(ex); }
        }
        public static void Menu()
        {
            try { if (menu != null && (Main.gameMenu || Main.netMode != 0)) menu(); } catch (Exception ex) { Fail(ex); }
        }
        public static bool Chat(string text)
        {
            try { return command != null && !Main.gameMenu && Main.netMode == 0 && command(text); }
            catch (Exception ex) { Fail(ex); return true; }
        }
        public static bool ItemCheck(Player player)
        {
            if (!IsCompanion(player)) return false;
            int? previous = pickupPlayer;
            try
            {
                if (!previous.HasValue) pickupPlayer = Main.myPlayer;
                return use(player);
            }
            catch (Exception ex) { Fail(ex); return true; }
            finally { pickupPlayer = previous; }
        }
        public static bool IsCompanion(Player player) { return owns != null && owns(player); }
        public static bool DownCompanion(Player p) { return down != null && down(p); }

        public static void LifeRegen(Player p)
        {
            if (!IsCompanion(p)) { p.UpdateLifeRegen(); return; }
            p.statLifeMax = p.statLifeMax2 = Math.Max(1,Main.LocalPlayer.statLifeMax2);
            p.statLife = Math.Min(p.statLife,p.statLifeMax2);
            int real = Main.myPlayer;
            int? previous = pickupPlayer;
            try
            {
                pickupPlayer = previous ?? real;
                Main.myPlayer = p.whoAmI;
                p.UpdateLifeRegen();
                if (!p.dead) p.Update_NPCCollision();
            }
            finally { Main.myPlayer=real; pickupPlayer=previous; }
        }

        public static void EnemyHits(Projectile shot, Rectangle hitbox)
        {
            if (enemyHits == null || Main.netMode != 0 || !shot.active || !shot.hostile) return;
            int? previous=pickupPlayer;
            try { pickupPlayer=previous ?? Main.myPlayer; enemyHits(shot,hitbox); }
            finally { pickupPlayer=previous; }
        }

        public static void UpdateProjectile(Projectile shot, int index)
        {
            if (updateShot == null || !shot.active || Main.netMode != 0 || shot.hostile ||
                shot.owner < 0 || shot.owner >= Main.maxPlayers || !IsCompanion(Main.player[shot.owner]))
            {
                shot.Update(index);
                return;
            }
            int? previous = pickupPlayer;
            try
            {
                if (!previous.HasValue) pickupPlayer = Main.myPlayer;
                updateShot(shot, index);
            }
            finally { pickupPlayer = previous; }
        }
    }
}
