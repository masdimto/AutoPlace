using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using TerrariaApi.Server;
using TShockAPI;

namespace AutoPlacePlugin
{
    [ApiVersion(2, 1)]
    public class AutoPlace : TerrariaPlugin
    {
        public override string Name => "AutoPlace";
        public override string Author => "Custom";
        public override Version Version => new Version(5, 2, 0);
        public override string Description => "Flexible builder plugin with Ice Rod tile detection, directional box, and custom dimensions.";

        public AutoPlace(Main game) : base(game) { }

        // Menyimpan 1 titik referensi utama per pemain
        private Dictionary<int, Point> playerPoints = new Dictionary<int, Point>();

        public override void Initialize()
        {
            // Menggunakan Hook GetData untuk mendeteksi aksi tile (ketika klik pakai Ice Rod)
            ServerApi.Hooks.NetGetData.Register(this, OnGetData);
            Commands.ChatCommands.Add(new Command("autoblock.use", AutoPlaceCommand, "autoblock", "autoplace", "ab"));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ServerApi.Hooks.NetGetData.Deregister(this, OnGetData);
            }
            base.Dispose(disposing);
        }

        // 1. Tangkap paket data saat pemain mengirim aksi tile ke server
        private void OnGetData(GetDataEventArgs args)
        {
            // PacketTypes.Tile mencakup aksi pemain menaruh tile / menggunakan item berbasis tile seperti Ice Rod
            if (args.MsgId == PacketTypes.Tile)
            {
                TSPlayer tsply = TShock.Players[args.Who];
                if (tsply == null || !tsply.Active) return;

                // Cek apakah pemain sedang memegang Ice Rod (Item ID 733) di slot hotbar aktifnya
                if (tsply.TPlayer.inventory[tsply.TPlayer.selectedItem].type == 733)
                {
                    using (var data = new System.IO.BinaryReader(new System.IO.MemoryStream(args.Msg.readBuffer, args.Index, args.Length)))
                    {
                        byte action = data.ReadByte();
                        int x = data.ReadInt16();
                        int y = data.ReadInt16();

                        // Aksi 1 atau sejenisnya biasanya menandakan player menaruh/mengklik tile
                        if (action == 1 || action == 0) 
                        {
                            int playerID = tsply.Index;
                            Point clickedPoint = new Point(x, y);

                            playerPoints[playerID] = clickedPoint;
                            tsply.SendSuccessMessage($"[AutoPlace] Titik sudah ditandai di X:{clickedPoint.X}, Y:{clickedPoint.Y}! Ketik /autoplace help");
                            
                            // Batalkan paket asli supaya es bawaan Ice Rod tidak merusak dunia/menumpuk blok
                            args.Handled = true;
                            // Kirim ulang koreksi tile ke client agar tidak terjadi desync
                            NetMessage.SendTileSquare(tsply.Index, x, y, 3);
                        }
                    }
                }
            }
        }

        // 2. Command Eksekusi dengan Opsi Arah, Ukuran, dan Help
        private void AutoPlaceCommand(CommandArgs args)
        {
            TSPlayer player = args.Player;
            int playerID = player.Index;

            if (args.Parameters.Count == 0 || args.Parameters[0].ToLower() == "help")
            {
                player.SendInfoMessage("=== PANDUAN AUTOPLACE ===");
                player.SendInfoMessage("1. Klik 1 titik di dunia menggunakan **Ice Rod** (notifikasi titik ditandai akan muncul).");
                player.SendInfoMessage("2. Pegang item block atau ember cairan (air/lava/madu) di hotbar.");
                player.SendInfoMessage("3. Format Command:");
                player.SendInfoMessage("   • `/autoplace box <lebar> <tinggi> <arah>`");
                player.SendInfoMessage("   • `/autoplace line <panjang> <arah>`");
                player.SendInfoMessage("   Arah Kotak (box): `rb` (Kanan-Bawah), `ra` (Kanan-Atas), `lb` (Kiri-Bawah), `la` (Kiri-Atas).");
                player.SendInfoMessage("   Arah Garis (line): `r` (Kanan), `l` (Kiri), `b` (Bawah), `a` (Atas).");
                player.SendInfoMessage("   Contoh: `/autoplace box 150 150 rb`");
                return;
            }

            if (!playerPoints.ContainsKey(playerID))
            {
                player.SendErrorMessage("[AutoPlace] Kamu belum menandai titik awal! Klik 1 kali menggunakan Ice Rod terlebih dahulu.");
                return;
            }

            string mode = args.Parameters[0].ToLower(); // box atau line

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
                player.SendSuccessMessage($"[AutoPlace] Berhasil membuat kotak ukuran {width}x{height} (arah: {direction})!");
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

                player.SendSuccessMessage($"[AutoPlace] Berhasil membuat garis sepanjang {width} blok (arah: {direction})!");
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
