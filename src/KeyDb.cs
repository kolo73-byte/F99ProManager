// Disposizione dei tasti, codici HID e descrizione dei record della matrice.
// Gli indici dei tasti ("slot") vengono dal keymap.json di github.com/xx12ek/aula-f99-pro-hub:
// lo slot è colonna * 6 + riga ed è lo stesso per matrice tasti e tabella colori.
using System;
using System.Collections.Generic;

namespace F99ProManager
{
    public class KeyDef
    {
        public int Slot;
        public string Label;
        public float X, Y, W, H;
        public bool Round;
    }

    public class ScanDef
    {
        public int Scan;
        public int Ext;      // 0 = non esteso, 1 = esteso, 2 = qualsiasi
        public int Slot;     // -1 = tasto non presente sulla F99 Pro
        public int Hid;      // codice HID usage, -1 = non registrabile in una macro
        public int Special;  // 1 = volume +, 2 = volume -, 3 = muto (manopola)
        public string Name;
    }

    public class Item
    {
        public string Text;
        public int Value;
        public Item(string text, int value) { Text = text; Value = value; }
        public override string ToString() { return Text; }
    }

    public static class KeyDb
    {
        public const int KnobSlot = 108;
        public const int FnSlot = 59;
        public const float KeyH = 27f;
        public static readonly float[] RowY = { 28f, 64f, 95f, 126f, 157f, 188f };

        public static readonly List<KeyDef> Keys = new List<KeyDef>();
        private static readonly Dictionary<int, KeyDef> bySlot = new Dictionary<int, KeyDef>();
        private static readonly List<ScanDef> scans = new List<ScanDef>();

        public static readonly List<Item> HidUsages = new List<Item>();
        public static readonly List<Item> Consumer = new List<Item>();
        public static readonly List<Item> Builtin = new List<Item>();

        public static readonly string[] Effects =
        {
            "Spento", "Fisso", "Respiro", "Arcobaleno sognante", "Reattivo (si accende al tocco)",
            "Pioggia", "Ruota arcobaleno", "Increspature", "Stelle", "Impronte sulla neve",
            "Flusso continuo", "Seguire la corrente", "Come un'ombra", "Onda sinusoidale",
            "Scansione laterale", "Girandola", "Cascata arcobaleno", "Fioritura", "Tempesta rotante",
            "Personalizzato (colori per tasto)"
        };

        public static readonly string[] EffectColors =
        {
            "Rosso", "Verde", "Blu", "Giallo", "Magenta", "Ciano", "Bianco", "Casuale"
        };

        public static readonly int[] SleepSeconds = { 60, 90, 120, 180, 240, 300, 600, 900, 1200 };
        public static readonly int[] SleepCodes = { 2, 3, 4, 6, 8, 10, 20, 30, 40 };

        static KeyDb()
        {
            BuildLayout();
            BuildScans();
            BuildUsages();
        }

        private static void K(int slot, string label, float x, int row, float w)
        {
            K(slot, label, x, row, w, 1);
        }

        private static void K(int slot, string label, float x, int row, float w, int rows)
        {
            var k = new KeyDef();
            k.Slot = slot;
            k.Label = label;
            k.X = x;
            k.Y = RowY[row];
            k.W = w + 8;
            k.H = rows == 1 ? KeyH : (RowY[row + rows - 1] - RowY[row] + KeyH);
            Keys.Add(k);
            bySlot[slot] = k;
        }

        private static void BuildLayout()
        {
            // riga 0
            K(0, "Esc", 18, 0, 20);
            int[] fSlots = { 12, 18, 24, 30, 36, 42, 48, 54, 60, 66, 72, 78 };
            float[] fX = { 79, 110, 141, 172, 218, 249, 280, 311, 356, 388, 419, 450 };
            for (int i = 0; i < 12; i++) K(fSlots[i], "F" + (i + 1), fX[i], 0, 20);
            K(84, "Canc", 487, 0, 20);
            K(90, "Scorr", 523, 0, 20);
            K(96, "Calc", 554, 0, 20);
            K(KnobSlot, "Knob", 612, 0, 20);
            bySlot[KnobSlot].Round = true;

            // riga 1
            K(1, "`", 18, 1, 20);
            int[] dSlots = { 7, 13, 19, 25, 31, 37, 43, 49, 55, 61 };
            string digits = "1234567890";
            for (int i = 0; i < 10; i++) K(dSlots[i], digits[i].ToString(), 49 + 31 * i, 1, 20);
            K(67, "-", 359, 1, 20);
            K(73, "=", 390, 1, 20);
            K(79, "Backspace", 421, 1, 47);
            K(85, "Home", 486, 1, 20);
            K(91, "BlocNum", 523, 1, 20);
            K(97, "/", 554, 1, 20);
            K(103, "*", 585, 1, 20);
            K(109, "-", 616, 1, 20);

            // riga 2
            K(2, "Tab", 19, 2, 34);
            int[] qSlots = { 8, 14, 20, 26, 32, 38, 44, 50, 56, 62 };
            string q = "QWERTYUIOP";
            for (int i = 0; i < 10; i++) K(qSlots[i], q[i].ToString(), 65 + 31 * i, 2, 20);
            K(68, "[", 375, 2, 20);
            K(74, "]", 406, 2, 20);
            K(80, "\\", 437, 2, 31);
            K(86, "PgSu", 486, 2, 20);
            K(92, "7", 523, 2, 20);
            K(98, "8", 554, 2, 20);
            K(104, "9", 585, 2, 20);
            K(110, "+", 616, 2, 20, 2);

            // riga 3
            K(3, "Caps", 19, 3, 42);
            int[] aSlots = { 9, 15, 21, 27, 33, 39, 45, 51, 57 };
            string a = "ASDFGHJKL";
            for (int i = 0; i < 9; i++) K(aSlots[i], a[i].ToString(), 72 + 31 * i, 3, 20);
            K(63, ";", 351, 3, 20);
            K(69, "'", 382, 3, 20);
            K(81, "Invio", 413, 3, 55);
            K(87, "PgGiù", 486, 3, 20);
            K(93, "4", 523, 3, 20);
            K(99, "5", 554, 3, 20);
            K(105, "6", 585, 3, 20);

            // riga 4
            K(4, "Shift", 19, 4, 58);
            int[] zSlots = { 10, 16, 22, 28, 34, 40, 46 };
            string z = "ZXCVBNM";
            for (int i = 0; i < 7; i++) K(zSlots[i], z[i].ToString(), 88 + 31 * i, 4, 20);
            K(52, ",", 305, 4, 20);
            K(58, ".", 336, 4, 20);
            K(64, "/", 367, 4, 20);
            K(82, "Shift", 398, 4, 38);
            K(88, "↑", 449, 4, 20);
            K(94, "1", 523, 4, 20);
            K(100, "2", 554, 4, 20);
            K(106, "3", 585, 4, 20);
            K(112, "Invio", 616, 4, 20, 2);

            // riga 5
            K(5, "Ctrl", 19, 5, 28);
            K(11, "Win", 58, 5, 28);
            K(17, "Alt", 97, 5, 28);
            K(35, "Spazio", 136, 5, 180);
            K(53, "AltGr", 328, 5, 28);
            K(FnSlot, "Fn", 367, 5, 28);
            K(83, "←", 418, 5, 20);
            K(89, "↓", 449, 5, 20);
            K(95, "→", 480, 5, 20);
            K(101, "0", 523, 5, 50);
            K(107, ".", 585, 5, 20);
        }

        private static void S(int scan, int ext, int slot, int hid)
        {
            S(scan, ext, slot, hid, 0, null);
        }

        private static void S(int scan, int ext, int slot, int hid, int special, string name)
        {
            var s = new ScanDef();
            s.Scan = scan;
            s.Ext = ext;
            s.Slot = slot;
            s.Hid = hid;
            s.Special = special;
            s.Name = name;
            scans.Add(s);
        }

        private static void BuildScans()
        {
            // Codici di scansione "set 1" (indipendenti dal layout italiano/US) -> slot e codice HID
            S(0x01, 2, 0, 0x29);
            int[] dSlots = { 7, 13, 19, 25, 31, 37, 43, 49, 55, 61 };
            for (int i = 0; i < 10; i++) S(0x02 + i, 2, dSlots[i], 0x1E + i);
            S(0x0C, 2, 67, 0x2D);
            S(0x0D, 2, 73, 0x2E);
            S(0x0E, 2, 79, 0x2A);
            S(0x0F, 2, 2, 0x2B);
            int[] qSlots = { 8, 14, 20, 26, 32, 38, 44, 50, 56, 62 };
            string q = "QWERTYUIOP";
            for (int i = 0; i < 10; i++) S(0x10 + i, 0, qSlots[i], 0x04 + (q[i] - 'A'));
            S(0x1A, 2, 68, 0x2F);
            S(0x1B, 2, 74, 0x30);
            S(0x1C, 0, 81, 0x28);
            S(0x1C, 1, 112, 0x58);
            S(0x1D, 0, 5, 0xE0);
            S(0x1D, 1, -1, 0xE4, 0, "Ctrl destro");
            int[] aSlots = { 9, 15, 21, 27, 33, 39, 45, 51, 57 };
            string a = "ASDFGHJKL";
            for (int i = 0; i < 9; i++) S(0x1E + i, 0, aSlots[i], 0x04 + (a[i] - 'A'));
            S(0x27, 2, 63, 0x33);
            S(0x28, 2, 69, 0x34);
            S(0x29, 2, 1, 0x35);
            S(0x2A, 2, 4, 0xE1);
            S(0x2B, 2, 80, 0x31);
            int[] zSlots = { 10, 16, 22, 28, 34, 40, 46 };
            string z = "ZXCVBNM";
            for (int i = 0; i < 7; i++) S(0x2C + i, 0, zSlots[i], 0x04 + (z[i] - 'A'));
            S(0x33, 2, 52, 0x36);
            S(0x34, 2, 58, 0x37);
            S(0x35, 0, 64, 0x38);
            S(0x35, 1, 97, 0x54);
            S(0x36, 2, 82, 0xE5);
            S(0x37, 0, 103, 0x55);
            S(0x37, 1, -1, 0x46, 0, "Stamp");
            S(0x38, 0, 17, 0xE2);
            S(0x38, 1, 53, 0xE6);
            S(0x39, 2, 35, 0x2C);
            S(0x3A, 2, 3, 0x39);
            int[] fSlots = { 12, 18, 24, 30, 36, 42, 48, 54, 60, 66 };
            for (int i = 0; i < 10; i++) S(0x3B + i, 2, fSlots[i], 0x3A + i);
            S(0x45, 2, 91, 0x53);
            S(0x46, 2, 90, 0x47);
            S(0x47, 0, 92, 0x5F);
            S(0x47, 1, 85, 0x4A);
            S(0x48, 0, 98, 0x60);
            S(0x48, 1, 88, 0x52);
            S(0x49, 0, 104, 0x61);
            S(0x49, 1, 86, 0x4B);
            S(0x4A, 2, 109, 0x56);
            S(0x4B, 0, 93, 0x5C);
            S(0x4B, 1, 83, 0x50);
            S(0x4C, 2, 99, 0x5D);
            S(0x4D, 0, 105, 0x5E);
            S(0x4D, 1, 95, 0x4F);
            S(0x4E, 2, 110, 0x57);
            S(0x4F, 0, 94, 0x59);
            S(0x4F, 1, -1, 0x4D, 0, "Fine");
            S(0x50, 0, 100, 0x5A);
            S(0x50, 1, 89, 0x51);
            S(0x51, 0, 106, 0x5B);
            S(0x51, 1, 87, 0x4E);
            S(0x52, 0, 101, 0x62);
            S(0x52, 1, -1, 0x49, 0, "Ins");
            S(0x53, 0, 107, 0x63);
            S(0x53, 1, 84, 0x4C);
            S(0x56, 2, -1, 0x64, 0, "< >");
            S(0x57, 2, 72, 0x44);
            S(0x58, 2, 78, 0x45);
            S(0x5B, 1, 11, 0xE3);
            S(0x5C, 1, -1, 0xE7, 0, "Win destro");
            S(0x5D, 1, -1, 0x65, 0, "Menu");
            // tasti multimediali (estesi)
            S(0x30, 1, KnobSlot, -1, 1, "Volume +");
            S(0x2E, 1, KnobSlot, -1, 2, "Volume -");
            S(0x20, 1, KnobSlot, -1, 3, "Muto");
            S(0x21, 1, 96, -1, 0, "Calcolatrice");
        }

        private static void H(int code, string name)
        {
            HidUsages.Add(new Item(name, code));
        }

        private static void BuildUsages()
        {
            for (int i = 0; i < 26; i++) H(0x04 + i, ((char)('A' + i)).ToString());
            string digits = "1234567890";
            for (int i = 0; i < 10; i++) H(0x1E + i, digits[i].ToString());
            H(0x28, "Invio"); H(0x29, "Esc"); H(0x2A, "Backspace"); H(0x2B, "Tab"); H(0x2C, "Spazio");
            H(0x2D, "-  (tasto dopo lo 0)"); H(0x2E, "=  (tasto prima di Backspace)");
            H(0x2F, "[  (tasto dopo la P)"); H(0x30, "]"); H(0x31, "\\"); H(0x33, ";  (tasto dopo la L)");
            H(0x34, "'"); H(0x35, "`  (tasto sotto Esc)"); H(0x36, ","); H(0x37, "."); H(0x38, "/");
            H(0x39, "Bloc Maiusc");
            for (int i = 0; i < 12; i++) H(0x3A + i, "F" + (i + 1));
            H(0x46, "Stamp"); H(0x47, "Bloc Scorr"); H(0x48, "Pausa"); H(0x49, "Ins"); H(0x4A, "Home");
            H(0x4B, "Pag Su"); H(0x4C, "Canc"); H(0x4D, "Fine"); H(0x4E, "Pag Giù");
            H(0x4F, "Freccia destra"); H(0x50, "Freccia sinistra"); H(0x51, "Freccia giù"); H(0x52, "Freccia su");
            H(0x53, "Bloc Num"); H(0x54, "Tastierino /"); H(0x55, "Tastierino *"); H(0x56, "Tastierino -");
            H(0x57, "Tastierino +"); H(0x58, "Tastierino Invio");
            for (int i = 1; i <= 9; i++) H(0x58 + i, "Tastierino " + i);
            H(0x62, "Tastierino 0"); H(0x63, "Tastierino ."); H(0x64, "< >  (tasto ISO)"); H(0x65, "Menu contestuale");
            for (int i = 0; i < 12; i++) H(0x68 + i, "F" + (13 + i));
            H(0xE0, "Ctrl sinistro"); H(0xE1, "Shift sinistro"); H(0xE2, "Alt sinistro"); H(0xE3, "Win sinistro");
            H(0xE4, "Ctrl destro"); H(0xE5, "Shift destro"); H(0xE6, "AltGr"); H(0xE7, "Win destro");

            Consumer.Add(new Item("Volume +", 0xE9));
            Consumer.Add(new Item("Volume -", 0xEA));
            Consumer.Add(new Item("Muto", 0xE2));
            Consumer.Add(new Item("Play / Pausa", 0xCD));
            Consumer.Add(new Item("Traccia successiva", 0xB5));
            Consumer.Add(new Item("Traccia precedente", 0xB6));
            Consumer.Add(new Item("Stop", 0xB7));
            Consumer.Add(new Item("Calcolatrice", 0x192));
            Consumer.Add(new Item("Posta", 0x18A));
            Consumer.Add(new Item("Esplora file", 0x194));
            Consumer.Add(new Item("Browser: home", 0x223));
            Consumer.Add(new Item("Browser: indietro", 0x224));
            Consumer.Add(new Item("Browser: avanti", 0x225));
            Consumer.Add(new Item("Browser: aggiorna", 0x227));
            Consumer.Add(new Item("Cerca", 0x221));
            Consumer.Add(new Item("Luminosità schermo +", 0x6F));
            Consumer.Add(new Item("Luminosità schermo -", 0x70));

            Builtin.Add(new Item("Blocca il tasto Win", 0x01));
            Builtin.Add(new Item("Bluetooth canale 1", 0x05));
            Builtin.Add(new Item("Bluetooth canale 2", 0x06));
            Builtin.Add(new Item("Bluetooth canale 3", 0x07));
            Builtin.Add(new Item("Modalità 2.4 GHz", 0x08));
            Builtin.Add(new Item("Modalità gioco", 0x0A));
            Builtin.Add(new Item("Mostra livello batteria", 0x0C));
            Builtin.Add(new Item("Sistema: Windows", 0x18));
            Builtin.Add(new Item("Sistema: Android", 0x19));
            Builtin.Add(new Item("Sistema: macOS", 0x1A));
            Builtin.Add(new Item("Sistema: Linux", 0x1B));
            Builtin.Add(new Item("Manopola / tasto modalità (funzione originale)", 0x1D));
            // 0x04 = ripristino di fabbrica: volutamente non assegnabile
        }

        public static KeyDef BySlot(int slot)
        {
            KeyDef k;
            return bySlot.TryGetValue(slot, out k) ? k : null;
        }

        public static string SlotName(int slot)
        {
            var k = BySlot(slot);
            if (k == null) return "slot " + slot;
            if (slot == KnobSlot) return "Pressione manopola";
            return k.Label;
        }

        public static ScanDef Lookup(int scan, bool ext, int vk)
        {
            if (vk == 0xAF) return Find(0x30, 1);
            if (vk == 0xAE) return Find(0x2E, 1);
            if (vk == 0xAD) return Find(0x20, 1);
            if (vk == 0xB7) return Find(0x21, 1);
            if (scan == 0) return null;
            ScanDef any = null;
            foreach (var s in scans)
            {
                if (s.Scan != scan) continue;
                if (s.Ext == 2)
                {
                    if (any == null) any = s;
                }
                else if ((s.Ext == 1) == ext)
                {
                    return s;
                }
            }
            return any;
        }

        private static ScanDef Find(int scan, int ext)
        {
            foreach (var s in scans) if (s.Scan == scan && s.Ext == ext) return s;
            return null;
        }

        public static string HidName(int usage)
        {
            foreach (var i in HidUsages) if (i.Value == usage) return i.Text;
            return "HID 0x" + usage.ToString("X2");
        }

        public static string ShortHidName(int usage)
        {
            string n = HidName(usage);
            int sp = n.IndexOf("  (");
            return sp > 0 ? n.Substring(0, sp) : n;
        }

        private static string NameIn(List<Item> list, int value, string fallback)
        {
            foreach (var i in list) if (i.Value == value) return i.Text;
            return fallback;
        }

        public static string ModifierText(int mask)
        {
            var parts = new List<string>();
            if ((mask & 0x01) != 0) parts.Add("Ctrl");
            if ((mask & 0x02) != 0) parts.Add("Shift");
            if ((mask & 0x04) != 0) parts.Add("Alt");
            if ((mask & 0x08) != 0) parts.Add("Win");
            if ((mask & 0x10) != 0) parts.Add("Ctrl dx");
            if ((mask & 0x20) != 0) parts.Add("Shift dx");
            if ((mask & 0x40) != 0) parts.Add("AltGr");
            return string.Join("+", parts.ToArray());
        }

        /// <summary>Descrizione leggibile di un record di 4 byte della matrice.</summary>
        public static string Describe(byte b0, byte b1, byte b2, byte b3)
        {
            switch (b0)
            {
                case 0:
                    if (b1 == 0 && b2 == 0 && b3 == 0) return "Disattivato";
                    {
                        string mods = ModifierText(b1);
                        string key = b3 == 0 ? "" : ShortHidName(b3);
                        if (mods.Length > 0 && key.Length > 0) return mods + "+" + key;
                        return mods.Length > 0 ? mods : key;
                    }
                case 1:
                    return "Comando interno #" + b1;
                case 2:
                    {
                        int u = (b2 << 8) | b3;
                        return "Multimediale: " + NameIn(Consumer, u, "0x" + u.ToString("X3"));
                    }
                case 3:
                    return "Macro " + (b3 + 1) + " (modo " + b1 + ", parametro " + b2 + ")";
                case 5:
                    {
                        var p = new List<string>();
                        if ((b1 & 1) != 0) p.Add("sinistro");
                        if ((b1 & 2) != 0) p.Add("destro");
                        if ((b1 & 4) != 0) p.Add("centrale");
                        return "Mouse: " + (p.Count > 0 ? string.Join("+", p.ToArray()) : ("0x" + b1.ToString("X2")));
                    }
                case 7:
                    if (b3 == 0x04) return "Funzione: ripristino di fabbrica";
                    return "Funzione: " + NameIn(Builtin, b3, "#0x" + b3.ToString("X2"));
                case 8:
                    return string.Format("Funzione composta {0:X2} {1:X2} {2:X2}", b1, b2, b3);
                case 0x0D:
                    return "Fn";
                default:
                    return string.Format("Grezzo {0:X2} {1:X2} {2:X2} {3:X2}", b0, b1, b2, b3);
            }
        }

        /// <summary>Etichetta breve da disegnare sul tasto.</summary>
        public static string ShortDescribe(byte b0, byte b1, byte b2, byte b3)
        {
            string d = Describe(b0, b1, b2, b3);
            if (d.StartsWith("Multimediale: ")) d = d.Substring(14);
            if (d.StartsWith("Funzione: ")) d = d.Substring(10);
            if (d.StartsWith("Macro ")) d = "M" + (b3 + 1);
            if (d == "Disattivato") d = "—";
            if (d.Length > 12) d = d.Substring(0, 11) + "…";
            return d;
        }
    }
}
