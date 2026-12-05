using System;
using System.IO;
using Terraria;

namespace PhantomCompanions
{
    public static partial class Squad
    {
        private const int PackSize = 40;
        private static Item[][] packs;
        private static string packFile;
        private static readonly int[,] savedSupplies = new int[3,PackSize];

        private static void LoadPacks()
        {
            string directory = Path.Combine(Main.SavePath, "PhantomCompanions");
            packFile = Path.Combine(directory, Main.ActiveWorldFileData.UniqueId.ToString("N") + ".gear");
            Item[][] loaded = new Item[allies.Length][];
            using (BinaryReader r = File.Exists(packFile) ? new BinaryReader(File.OpenRead(packFile)) : null)
            {
                if (r != null && (r.ReadInt32() != 0x50484731 || r.BaseStream.Length != 4 + PackSize * allies.Length * 10))
                    throw new InvalidDataException("Invalid companion inventory: " + packFile);
                for (int i = 0; i < loaded.Length; i++)
                {
                    loaded[i] = new Item[PackSize];
                    for (int j = 0; j < PackSize; j++)
                    {
                        Item item = new Item();
                        if (r != null) item.DeserializeFrom(r, true);
                        loaded[i][j] = item;
                    }
                }
            }
            packs = loaded;
            RememberSupplies();
        }

        private static void ClearPacks() { packs = null; packFile = null; }
        private static void RememberSupplies()
        {
            for (int i = 0; i < packs.Length; i++)
                for (int j = 9; j < PackSize; j++) savedSupplies[i,j] = SupplyCount(packs[i][j]);
        }
        private static int SupplyCount(Item item)
        {
            if (item == null || item.IsAir) return 0;
            return item.ammo > 0 || (item.consumable && (item.healLife > 0 || item.healMana > 0)) ? item.stack : 0;
        }
        private static void SavePacks() { SavePacks(false); }
        private static void SavePacks(bool edited)
        {
            if (packs == null) return;
            for (int i = 0; i < packs.Length && !edited; i++)
                for (int j = 9; j < PackSize && !edited; j++) edited = savedSupplies[i,j] != SupplyCount(packs[i][j]);
            if (!edited) return;
            Directory.CreateDirectory(Path.GetDirectoryName(packFile));
            string tmp = packFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var w = new BinaryWriter(f))
                {
                    w.Write(0x50484731);
                    foreach (Item[] bag in packs) foreach (Item item in bag) item.Serialize(w, true);
                    w.Flush();
                    f.Flush(true);
                }
                if (File.Exists(packFile)) File.Replace(tmp, packFile, packFile + ".bak");
                else File.Move(tmp, packFile);
                RememberSupplies();
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        private static bool HasPackItems(int i) { return Array.Exists(packs[i], item => !item.IsAir); }
        private static Item[] Gear(Ally a)
        {
            if (a.Chest >= 0 && a.Chest < Main.chest.Length)
            {
                Chest chest = Main.chest[a.Chest];
                if (chest != null && chest.name == Name(a.Number) && !HasPackItems(a.Number)) return chest.item;
            }
            return packs[a.Number];
        }

        private static bool Accepts(int slot, Item item)
        {
            if (item.IsAir || slot >= 10) return true;
            if (slot == 0) return Weapon(item);
            if (slot == 1) return item.headSlot >= 0;
            if (slot == 2) return item.bodySlot >= 0;
            if (slot == 3) return item.legSlot >= 0;
            if (slot == 9) return item.ammo > 0;
            return item.accessory;
        }

        private static bool Transfer(Ally a, Item[] from, int src, Item[] to, int dst)
        {
            Item[] gear = Gear(a);
            if ((from != gear && from != owner.inventory) || (to != gear && to != owner.inventory)) return false;
            Item held = from[src], other = to[dst];
            if (held.IsAir || (from == to && src == dst)) return false;
            if (to == gear && !Accepts(dst, held)) return false;
            if (!other.IsAir && held.type == other.type && Item.CanStack(held, other))
            {
                int move = Math.Min(held.stack, other.maxStack - other.stack);
                if (move <= 0) return false;
                Item merged = other.Clone();
                merged.stack += move;
                Item remainder = held.Clone();
                remainder.stack -= move;
                if (remainder.stack == 0) remainder = new Item();
                from[src] = remainder;
                to[dst] = merged;
            }
            else
            {
                if (from == gear && !Accepts(src, other)) return false;
                from[src] = other;
                to[dst] = held;
            }
            try
            {
                if (gear == packs[a.Number] && (from == gear || to == gear)) SavePacks(true);
            }
            catch (IOException)
            {
                from[src] = held;
                to[dst] = other;
                Say("装备文件写入失败，本次移动已撤回。");
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                from[src] = held;
                to[dst] = other;
                Say("无法写入装备文件，本次移动已撤回。");
                return false;
            }
            if (a.Body != null) Equip(a);
            return true;
        }
    }
}
