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
        public override Version Version => new Version(1, 1, 0);
        public override string Description => "Builder plugin using player position command without strict limits.";

        public AutoPlaceCommand(Main game) : base(game) { }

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

        private void SetPointCommand(CommandArgs args)
        {
            TSPlayer player = args.Player;
            if (player == null || !player.Active) return;

            int tileX = (int)(player.TPlayer.position.X / 16f);
            int tileY = (int)(player.TPlayer.position.Y / 16f);

            playerPoints[player.Index] = new Point(tileX, tileY);
            player.SendSuccessMessage($"[AutoPlace] Titik disimpan di X:{tileX}, Y:{tileY}!");
        }

        private void ExecuteCommand(CommandArgs args)
        {
            TSPlayer player = args.Player;
            int playerID = player.Index;

            if (args.Parameters.Count == 0 || args.Parameters[0].ToLower() == "help")
            {
                player.SendInfoMessage("=== PANDUAN AUTOPLACE (NO LIMIT) ===");
                player.SendInfoMessage("1. Ketik `/titik` di posisi awal.");
                player.SendInfoMessage("2. Pegang blok atau ember cairan.");
                player.SendInfoMessage("3. Ketik `/autoplace box <lebar> <tinggi> <arah>` atau `/autoplace line <panjang> <arah>`");
                return;
            }

            if (!playerPoints.ContainsKey(playerID))
            {
                player.SendErrorMessage("[AutoPlace] Belum ada titik! Ketik `/titik` dulu.");
                return;
            }

            string mode = args.Parameters[0].ToLower();

            if (mode != "box" && mode != "line")
            {
                player.SendErrorMessage("[AutoPlace] Mode salah! Gunakan `box` atau `line`.");
                return;
            }

            if (args.Parameters.Count < 3)
            {
                player.SendErrorMessage("[AutoPlace] Format kurang lengkap!");
                return;
            }

            int width = 0, height = 0;
            string direction = "";

            if (mode == "box")
            {
                if (!int.TryParse(args.Parameters[1], out width) || !int.TryParse(args.Parameters[2], out height))
                {
                    player.SendErrorMessage("[AutoPlace] Ukuran harus angka!");
                    return;
                }
                direction = args.Parameters.Count > 3 ? args.Parameters[3].ToLower() : "rb";
            }
            else if (mode == "line")
            {
                if (!int.TryParse(args.Parameters[1], out width))
                {
                    player.SendErrorMessage("[AutoPlace] Panjang harus angka!");
                    return;
                }
                direction = args.Parameters.Count > 2 ? args.Parameters[2].ToLower() : "r";
            }

            // Batasan sudah dihapus/dinaikin jauh agar kamu bebas berekspresi

            Item heldItem = player.TPlayer.inventory[player.TPlayer.selectedItem];
            bool isWater = (heldItem.type == ItemID.WaterBucket || heldItem.type == ItemID.BottomlessBucket);
            bool isLava = (heldItem.type == ItemID.LavaBucket || heldItem.type == ItemID.BottomlessLavaBucket);
            bool isHoney = (heldItem.type == ItemID.HoneyBucket || heldItem.type == ItemID.BottomlessHoneyBucket);

            if (!isWater && !isLava && !isHoney && heldItem.createTile < 0)
            {
                player.SendErrorMessage("[AutoPlace] Pegang block atau ember cairan yang valid!");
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
                player.SendSuccessMessage($"[AutoPlace] Berhasil membuat kotak ukuran {width}x{height}!");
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
