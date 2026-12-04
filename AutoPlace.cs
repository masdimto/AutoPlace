using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using TerrariaApi.Server;
using TShockAPI;

namespace AutoPlaceCommandPlugin
{
    [ApiVersion(2, 1)]
    public class AutoPlaceCommand : TerrariaPlugin
    {
        public override string Name => "AutoPlaceCommand";
        public override string Author => "Custom";
        public override Version Version => new Version(1, 0, 0);
        public override string Description => "Builder plugin using player position command instead of items.";

        public AutoPlaceCommand(Main game) : base(game) { }

        // Menyimpan titik koordinat anchor per pemain
        private Dictionary<int, Point> playerPoints = new Dictionary<int, Point>();

        public override void Initialize()
        {
            Commands.ChatCommands.Add(new Command("autoblock.use", SetPointCommand, "titik", "tp1"));
            Commands.ChatCommands.Add(new Command("autoblock.use", ExecuteCommand, "autoblock", "autoplace", "ab"));
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
        }

        // 1. Command /titik untuk merekam posisi player saat ini (termasuk saat terbang)
        private void SetPointCommand(CommandArgs args)
        {
            TSPlayer player = args.Player;
            if (player == null || !player.Active) return;

            // Mengambil posisi tile tempat player berada (dibagi 16 untuk konversi pixel ke tile coordinate)
            int tileX = (int)(player.TPlayer.position.X / 16f);
            int tileY = (int)(player.TPlayer.position.Y / 16f);

            playerPoints[player.Index] = new Point(tileX, tileY);
            player.SendSuccessMessage($"[AutoPlace] Titik berhasil disimpan di X:{tileX}, Y:{tileY} (Posisi saat ini dicatat)!");
        }

        // 2. Command Eksekusi Utama
        private void ExecuteCommand(CommandArgs args)
        {
            TSPlayer player = args.Player;
            int playerID = player.Index;

            if (args.Parameters.Count == 0 || args.Parameters[0].ToLower() == "help")
            {
                player.SendInfoMessage("=== PANDUAN AUTOPLACE COMMAND ===");
                player.SendInfoMessage("1. Berdiri/terbang di posisi awal, lalu ketik: `/titik`");
                player.SendInfoMessage("2. Pegang item block atau ember cairan (air/lava/madu) di hotbar.");
                player.SendInfoMessage("3. Gunakan command eksekusi:");
                player.SendInfoMessage("   • `/autoplace box <lebar> <tinggi> <arah>`");
                player.SendInfoMessage("   • `/autoplace line <panjang> <arah>`");
                player.SendInfoMessage("   Arah Kotak (box): `rb` (Kanan-Bawah), `ra` (Kanan-Atas), `lb` (Kiri-Bawah), `la` (Kiri-Atas).");
                player.SendInfoMessage("   Arah Garis (line): `r` (Kanan), `l` (Kiri), `b` (Bawah), `a` (Atas).");
                player.SendInfoMessage("   Contoh: `/autoplace box 150 150 rb`");
                return;
            }

            if (!playerPoints.ContainsKey(playerID))
            {
                player.SendErrorMessage("[AutoPlace] Kamu belum menentukan titik! Ketik `/titik` terlebih dahulu di tempatmu berdiri/terbang.");
                return;
            }

            string mode = args.Parameters[0].ToLower();

            if (mode != "box" && mode != "line")
            {
                player.SendErrorMessage("[AutoPlace] Mode tidak valid! Gunakan `box` atau `line`. Ketik `/autoplace help` untuk bantuan.");
                return;
            }

            if (args.Parameters.Count < 3)
            {
                player.SendErrorMessage("[AutoPlace] Format kurang lengkap! Contoh: `/autoplace box 150 150 rb`");
                return;
            }

            int width = 0, height = 0;
            string direction = "";

            if (mode == "box")
            {
                if (!int.TryParse(args.Parameters[1], out width) || !int.TryParse(args.Parameters[2], out height))
                {
                    player.SendErrorMessage("[AutoPlace] Ukuran lebar dan tinggi harus berupa angka!");
                    return;
                }
                direction = args.Parameters.Count > 3 ? args.Parameters[3].ToLower() : "rb";
            }
            else if (mode == "line")
            {
                if (!int.TryParse(args.Parameters[1], out width))
                {
                    player.SendErrorMessage("[AutoPlace] Panjang garis harus berupa angka!");
                    return;
                }
                direction = args.Parameters.Count > 2 ? args.Parameters[2].ToLower() : "r";
            }

            if (width > 500 || height > 500 || (width * height > 250000))
            {
                player.SendErrorMessage("[AutoPlace] Ukuran terlalu besar! Maksimal total 250.000 blok per eksekusi.");
                return;
            }

            Item heldItem = player.TPlayer.inventory[player.TPlayer.selectedItem];
            bool isWater = (heldItem.type == ItemID.WaterBucket || heldItem.type == ItemID.BottomlessBucket);
            bool isLava = (heldItem.type == ItemID.LavaBucket || heldItem.type == ItemID.BottomlessLavaBucket);
            bool isHoney = (heldItem.type == ItemID.HoneyBucket || heldItem.type == ItemID.BottomlessHoneyBucket);

            if (!isWater && !isLava && !isHoney && heldItem.createTile < 0)
            {
                player.SendErrorMessage("[AutoPlace] Pegang Ember cairan atau Block yang valid di hotbar tanganmu!");
                return;
            }

            Point start = playerPoints[playerID];
            int startX = start.X;
            int startY = start.Y;

            int minX = startX, maxX = startX, minY = startY, maxY = startY;

            if (mode == "box")
            {
                switch (direction)
                {
                    case "rb": 
                        minX = startX; maxX = startX + width;
                        minY = startY; maxY = startY + height;
                        break;
                    case "ra": 
                        minX = startX; maxX = startX + width;
                        minY = startY - height; maxY = startY;
                        break;
                    case "lb": 
                        minX = startX - width; maxX = startX;
                        minY = startY; maxY = startY + height;
                        break;
                    case "la": 
                        minX = startX - width; maxX = startX;
                        minY = startY - height; maxY = startY;
                        break;
                    default:
                        minX = startX; maxX = startX + width;
                        minY = startY; maxY = startY + height;
                        break;
                }

                for (int x = minX; x <= maxX; x++)
                {
                    for (int y = minY; y <= maxY; y++)
                    {
                        if (!WorldGen.InWorld(x, y)) continue;
                        ApplyMaterial(x, y, heldItem, isWater, isLava, isHoney);
                    }
                }
                player.SendSuccessMessage($"[AutoPlace] Berhasil membuat kotak ukuran {width}x{height} dari posisi awal!");
            }
            else if (mode == "line")
            {
                int endX = startX, endY = startY;
                switch (direction)
                {
                    case "r": endX = startX + width; endY = startY; break; 
                    case "l": endX = startX - width; endY = startY; break; 
                    case "b": endX = startX; endY = startY + width; break; 
                    case "a": endX = startX; endY = startY - width; break; 
                    default: endX = startX + width; endY = startY; break;
                }

                DrawLine(startX, startY, endX, endY, heldItem, isWater, isLava, isHoney);
                minX = Math.Min(startX, endX);
                maxX = Math.Max(startX, endX);
                minY = Math.Min(startY, endY);
                maxY = Math.Max(startY, endY);

                player.SendSuccessMessage($"[AutoPlace] Berhasil membuat garis sepanjang {width} blok!");
            }

            int finalWidth = maxX - minX + 1;
            int finalHeight = maxY - minY + 1;
            TSPlayer.All.SendTileRect((short)minX, (short)minY, (byte)Math.Min(finalWidth, 255), (byte)Math.Min(finalHeight, 255));
        }

        private void ApplyMaterial(int x, int y, Item heldItem, bool isWater, bool isLava, bool isHoney)
        {
            if (isWater)
            {
                Main.tile[x, y].liquidType(LiquidID.Water);
                Main.tile[x, y].liquid = 255;
            }
            else if (isLava)
            {
                Main.tile[x, y].liquidType(LiquidID.Lava);
                Main.tile[x, y].liquid = 255;
            }
            else if (isHoney)
            {
                Main.tile[x, y].liquidType(LiquidID.Honey);
                Main.tile[x, y].liquid = 255;
            }
            else
            {
                WorldGen.PlaceTile(x, y, heldItem.createTile, true, true, -1, heldItem.placeStyle);
            }
        }

        private void DrawLine(int x0, int y0, int x1, int y1, Item heldItem, bool isWater, bool isLava, bool isHoney)
        {
            int dx = Math.Abs(x1 - x0);
            int dy = Math.Abs(y1 - y0);
            int sx = x0 < x1 ? 1 : -1;
            int sy = y0 < y1 ? 1 : -1;
            int err = dx - dy;

            while (true)
            {
                if (WorldGen.InWorld(x0, y0))
                {
                    ApplyMaterial(x0, y0, heldItem, isWater, isLava, isHoney);
                }

                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 > -dy)
                {
                    err -= dy;
                    x0 += sx;
                }
                if (e2 < dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }
    }
}
