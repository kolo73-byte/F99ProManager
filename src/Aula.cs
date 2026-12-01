// Protocollo HID della AULA F99 Pro.
// Basato sul lavoro di reverse engineering della community, in particolare
// github.com/xx12ek/aula-f99-pro-hub (licenza MIT), docs/PROTOCOL.md, core/aula.py e core/macro.py.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace F99ProManager
{
    public enum LinkType { None, Wired, Wireless }

    public class AulaException : Exception
    {
        public AulaException(string message) : base(message) { }
    }

    public class AulaKeyboard : IDisposable
    {
        public const ushort WiredVid = 0x258A, WiredPid = 0x010C;
        public const ushort WirelessVid = 0x3554, WirelessPid = 0xFA09;
        public const int ConfigLen = 128, MatrixLen = 512, RgbLen = 378, MacroLen = 0x2800, LedSlots = 126;
        private const int WiredFrame = 520, WiredChunk = 512, WirelessFrame = 20, WirelessChunk = 14;

        private HidDevice dev;
        public readonly object Sync = new object();
        public LinkType Link { get; private set; }
        public byte[] Identity { get; private set; }

        public HidDeviceInfo DeviceInfo { get { return dev == null ? null : dev.Info; } }
        public bool IsWired { get { return Link == LinkType.Wired; } }
        public bool IsF99Pro { get { return Identity != null && Identity.Length >= 6 && Identity[5] == 0x58; } }

        private AulaKeyboard(HidDevice d, LinkType link)
        {
            dev = d;
            Link = link;
        }

        // ------------------------------------------------------------------ connessione

        /// <summary>preference: Wired = solo cavo, Wireless = solo ricevitore, None = automatico (prima il cavo).</summary>
        public static AulaKeyboard Connect(StringBuilder log, LinkType preference)
        {
            var wired = preference == LinkType.Wireless ? new List<HidDeviceInfo>() : HidDevice.Enumerate(WiredVid, WiredPid);
            foreach (var info in wired) log.AppendLine("Cavo USB - trovata interfaccia: " + info);
            foreach (var info in wired)
            {
                if (info.UsagePage != 0xFF00 || info.Usage != 0x01) continue;
                if (info.FeatureLen < WiredFrame) continue;
                HidDevice d = null;
                try
                {
                    d = HidDevice.Open(info, false);
                    var kb = new AulaKeyboard(d, LinkType.Wired);
                    kb.ReadIdentity();
                    log.AppendLine("Connessa via cavo USB.");
                    return kb;
                }
                catch (Exception ex)
                {
                    log.AppendLine("  interfaccia senza risposta: " + ex.Message);
                    if (d != null) d.Dispose();
                }
            }

            var wl = preference == LinkType.Wired ? new List<HidDeviceInfo>() : HidDevice.Enumerate(WirelessVid, WirelessPid);
            foreach (var info in wl) log.AppendLine("Ricevitore 2.4 GHz - trovata interfaccia: " + info);
            foreach (var info in wl)
            {
                if (info.UsagePage != 0xFF02 || info.Usage != 0x02) continue;
                HidDevice d = null;
                try
                {
                    d = HidDevice.Open(info, true);
                    var kb = new AulaKeyboard(d, LinkType.Wireless);
                    try
                    {
                        kb.ReadIdentity();
                        log.AppendLine("Connessa via ricevitore 2.4 GHz.");
                    }
                    catch (Exception ex)
                    {
                        log.AppendLine("Ricevitore trovato ma la tastiera non risponde (spenta o in standby?): " + ex.Message);
                    }
                    return kb;
                }
                catch (Exception ex)
                {
                    log.AppendLine("  impossibile aprire: " + ex.Message);
                    if (d != null) d.Dispose();
                }
            }

            if (preference == LinkType.Wired && wired.Count == 0)
                log.AppendLine("Cavo USB: nessuna F99 Pro trovata (258A:010C). Il cavo collegato trasmette dati? Alcuni cavi servono solo a caricare.");
            else if (preference == LinkType.Wireless && wl.Count == 0)
                log.AppendLine("Ricevitore 2.4 GHz non trovato (3554:FA09). È inserito nel PC?");
            else if (wired.Count == 0 && wl.Count == 0)
            {
                log.AppendLine("Nessuna F99 Pro trovata (cercati 258A:010C via cavo e 3554:FA09 via 2.4 GHz).");
                log.AppendLine("Se la tastiera è in Bluetooth, la configurazione non è disponibile: usa il cavo USB.");
            }
            return null;
        }

        public void Dispose()
        {
            if (dev != null)
            {
                dev.Dispose();
                dev = null;
            }
        }

        // ------------------------------------------------------------------ trasporto via cavo (feature report 520 byte, ID 6)

        private static byte[] WiredHeader(byte cmd, byte param, int total, int index, int len)
        {
            var f = new byte[WiredFrame];
            f[0] = 6;
            f[1] = cmd;
            f[2] = param;
            f[3] = 0;
            f[4] = (byte)total;
            f[5] = (byte)index;
            f[6] = (byte)(len & 0xFF);
            f[7] = (byte)((len >> 8) & 0xFF);
            return f;
        }

        private int FeatureBufferLen
        {
            get { return Math.Max(WiredFrame, dev.Info.FeatureLen); }
        }

        private byte[] WiredRead(byte cmd, byte param, int length)
        {
            int total = (length + WiredChunk - 1) / WiredChunk;
            var result = new byte[length];
            int got = 0;
            for (int i = 0; i < total; i++)
            {
                int want = Math.Min(WiredChunk, length - i * WiredChunk);
                byte[] req = WiredHeader(cmd, param, total, i, want);
                byte[] rep = null;
                string diag = "";
                for (int attempt = 0; attempt < 3 && rep == null; attempt++)
                {
                    Thread.Sleep(15);
                    if (!dev.SetFeature(Pad(req, FeatureBufferLen)))
                    {
                        diag = "invio fallito, errore Windows " + System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                        Thread.Sleep(70);
                        continue;
                    }
                    Thread.Sleep(30);
                    for (int r = 0; r < 3; r++)
                    {
                        var b = new byte[FeatureBufferLen];
                        b[0] = 6;
                        bool got1 = dev.GetFeature(b);
                        if (got1 && b[1] == cmd)
                        {
                            rep = b;
                            break;
                        }
                        diag = got1
                            ? "risposta inattesa: " + Hex(Take(b, 16))
                            : "lettura fallita, errore Windows " + System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                        Thread.Sleep(70);
                    }
                }
                if (rep == null)
                {
                    string hint = diag.StartsWith("risposta inattesa")
                        ? " Probabilmente un altro programma sta usando la tastiera (SignalRGB, driver AULA o Epomaker): chiudilo e premi Connetti."
                        : "";
                    throw new AulaException(string.Format("Nessuna risposta al comando 0x{0:X2} (pacchetto {1}/{2}; {3}).{4}", cmd, i + 1, total, diag, hint));
                }
                int n = rep[6] | (rep[7] << 8);
                if (n == 0 || n > want || n > WiredChunk) n = want;
                Array.Copy(rep, 8, result, got, n);
                got += n;
            }
            return result;
        }

        private void WiredWrite(byte cmd, byte param, byte[] data)
        {
            int total = Math.Max(1, (data.Length + WiredChunk - 1) / WiredChunk);
            for (int i = 0; i < total; i++)
            {
                int len = Math.Min(WiredChunk, data.Length - i * WiredChunk);
                if (len < 0) len = 0;
                byte[] f = WiredHeader(cmd, param, total, i, len);
                if (len > 0) Array.Copy(data, i * WiredChunk, f, 8, len);
                bool ok = false;
                for (int attempt = 0; attempt < 3 && !ok; attempt++)
                {
                    Thread.Sleep(15);
                    ok = dev.SetFeature(Pad(f, FeatureBufferLen));
                    if (!ok) Thread.Sleep(70);
                }
                if (!ok) throw new AulaException(string.Format("Scrittura fallita (comando 0x{0:X2}, pacchetto {1}/{2})", cmd, i + 1, total));
                Thread.Sleep(50);
            }
        }

        // ------------------------------------------------------------------ trasporto 2.4 GHz (report 20 byte, ID 0x13)

        private static byte Checksum(byte[] p)
        {
            int s = 0;
            for (int i = 0; i < 19; i++) s += p[i];
            return (byte)(s & 0xFF);
        }

        private byte[] WirelessPacket(byte cmd, int total, int index, int op, byte[] data, int offset, int len)
        {
            var p = new byte[Math.Max(WirelessFrame, dev.Info.OutputLen)];
            p[0] = 0x13;
            p[1] = cmd;
            p[2] = (byte)total;
            p[3] = (byte)index;
            p[4] = (byte)((op << 4) | (len & 0x0F));
            if (len > 0) Array.Copy(data, offset, p, 5, len);
            p[19] = Checksum(p);
            return p;
        }

        private byte[] WirelessRead(byte cmd)
        {
            int inLen = Math.Max(WirelessFrame, dev.Info.InputLen);
            var buf = new byte[inLen];
            for (int i = 0; i < 200; i++)
            {
                if (dev.Read(buf, 1) <= 0) break;
            }
            if (!dev.Write(WirelessPacket(cmd, 1, 0, 0, null, 0, 0), 500))
                throw new AulaException("Invio al ricevitore 2.4 GHz fallito");

            var parts = new Dictionary<int, byte[]>();
            int total = -1;
            int seen = 0;
            string firstSeen = null;
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(1800);
            while (DateTime.UtcNow < deadline)
            {
                int n = dev.Read(buf, 300);
                if (n <= 0) continue;
                seen++;
                if (firstSeen == null) firstSeen = Hex(Take(buf, 20));
                if (buf[0] != 0x13) continue;
                if ((buf[1] & 0x7F) != (cmd & 0x7F)) continue;
                if (buf[19] != Checksum(buf)) continue;
                if ((buf[1] & 0x80) != 0) throw new AulaException(string.Format("La tastiera ha rifiutato il comando 0x{0:X2}", cmd));
                total = buf[2];
                int idx = buf[3];
                int len = buf[4] & 0x0F;
                var chunk = new byte[len];
                Array.Copy(buf, 5, chunk, 0, len);
                parts[idx] = chunk;
                if (total > 0 && parts.Count >= total) break;
            }
            if (total <= 0 || parts.Count < total)
                throw new AulaException(string.Format("Nessuna risposta dal ricevitore al comando 0x{0:X2} ({1} pacchetti ricevuti{2})", cmd, seen,
                    firstSeen == null ? "" : ", primo: " + firstSeen));

            var ms = new MemoryStream();
            for (int i = 0; i < total; i++)
            {
                byte[] c;
                if (!parts.TryGetValue(i, out c)) throw new AulaException("Risposta 2.4 GHz incompleta");
                ms.Write(c, 0, c.Length);
            }
            return ms.ToArray();
        }

        private void WirelessWrite(byte cmd, byte[] data)
        {
            int total = Math.Max(1, (data.Length + WirelessChunk - 1) / WirelessChunk);
            for (int i = 0; i < total; i++)
            {
                int len = Math.Min(WirelessChunk, data.Length - i * WirelessChunk);
                if (!dev.Write(WirelessPacket(cmd, total, i, 1, data, i * WirelessChunk, len), 500))
                    throw new AulaException("Invio al ricevitore 2.4 GHz fallito");
                Thread.Sleep(20);
            }
            Thread.Sleep(50);
        }

        // ------------------------------------------------------------------ comandi

        private void RequireWired(string what)
        {
            if (!IsWired)
                throw new AulaException("Per " + what + " serve il cavo USB: in 2.4 GHz il firmware accetta solo letture.");
        }

        public byte[] ReadIdentity()
        {
            byte[] id = IsWired ? WiredRead(0x82, 1, 6) : Take(WirelessRead(0x05), 6);
            Identity = id;
            return id;
        }

        /// <summary>[0] = percentuale, [1] = flag (0x10 = alimentata via USB / in carica).</summary>
        public int[] ReadBattery()
        {
            byte[] b = IsWired ? WiredRead(0x87, 2, 2) : WirelessRead(0x4A);
            if (b.Length < 2) throw new AulaException("Risposta batteria non valida");
            return new int[] { b[0], b[1] };
        }

        public byte[] ReadConfig()
        {
            Exception last = null;
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    byte[] c = IsWired ? WiredRead(0x84, 0, ConfigLen) : Take(WirelessRead(0x44), ConfigLen);
                    if (c.Length == ConfigLen && c[126] == 0x5A && c[127] == 0xA5) return c;
                    last = new AulaException("Pagina di configurazione non valida (marcatore 5A A5 assente)");
                }
                catch (Exception ex)
                {
                    last = ex;
                }
                Thread.Sleep(120);
            }
            throw last;
        }

        public void WriteConfig(byte[] page, bool verify)
        {
            if (page.Length != ConfigLen) throw new ArgumentException("La pagina di configurazione deve essere di 128 byte");
            var p = (byte[])page.Clone();
            p[126] = 0x5A;
            p[127] = 0xA5;
            if (IsWired) WiredWrite(0x04, 0, p);
            else WirelessWrite(0x04, p);
            if (!verify) return;
            Thread.Sleep(50);
            byte[] back = ReadConfig();
            if (!SameConfig(back, p))
                throw new AulaException("La tastiera non ha accettato la configurazione" +
                    (IsWired ? "." : " (in 2.4 GHz molte scritture non sono supportate: usa il cavo USB)."));
        }

        /// <summary>Legge la configurazione, salva un backup, applica la modifica, scrive e verifica.</summary>
        public byte[] PatchConfig(Action<byte[]> modify)
        {
            byte[] old = ReadConfig();
            Store.SaveBackup("config", old);
            var p = (byte[])old.Clone();
            modify(p);
            WriteConfig(p, true);
            return p;
        }

        // Byte che cambiano da soli (contatore manopola, flag modalità firmware): esclusi dal confronto.
        private static bool SameConfig(byte[] a, byte[] b)
        {
            for (int i = 0; i < ConfigLen; i++)
            {
                if (i == 0x38 || i == 0x1A) continue;
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        public byte[] ReadMatrix(int layer)
        {
            if (IsWired) return WiredRead(0x83, (byte)(layer & 3), MatrixLen);
            if (layer != 0) throw new AulaException("In 2.4 GHz si può leggere solo il livello base.");
            var d = WirelessRead(0x41);
            var r = new byte[MatrixLen];
            Array.Copy(d, r, Math.Min(d.Length, MatrixLen));
            return r;
        }

        public byte[] WriteMatrix(int layer, byte[] data)
        {
            RequireWired("modificare i tasti");
            byte[] old = ReadMatrix(layer);
            Store.SaveBackup("tasti_livello" + layer, old);
            var p = (byte[])data.Clone();
            // gli ultimi 4 byte di ogni livello sono un marcatore fisso: si conservano quelli originali
            Array.Copy(old, MatrixLen - 4, p, MatrixLen - 4, 4);
            WiredWrite(0x03, (byte)(layer & 3), p);
            Thread.Sleep(100);
            byte[] back = ReadMatrix(layer);
            if (!Same(back, p, MatrixLen))
            {
                WiredWrite(0x03, (byte)(layer & 3), old);
                throw new AulaException("Verifica dei tasti fallita: è stata ripristinata la configurazione precedente.");
            }
            return back;
        }

        public byte[] ReadRgb()
        {
            if (IsWired) return WiredRead(0x86, 0, RgbLen);
            return Take(WirelessRead(0x42), RgbLen);
        }

        public byte[] WriteRgb(byte[] data)
        {
            RequireWired("i colori per tasto");
            if (data.Length != RgbLen) throw new ArgumentException("La tabella colori deve essere di 378 byte");
            byte[] old = ReadRgb();
            Store.SaveBackup("colori", old);
            WiredWrite(0x06, 0, data);
            Thread.Sleep(80);
            byte[] back = ReadRgb();
            if (!Same(back, data, RgbLen))
            {
                WiredWrite(0x06, 0, old);
                throw new AulaException("Verifica dei colori fallita: è stata ripristinata la tabella precedente.");
            }
            return back;
        }

        public byte[] ReadMacros()
        {
            RequireWired("leggere le macro");
            return WiredRead(0x85, 0, MacroLen);
        }

        public void WriteMacros(byte[] bank)
        {
            RequireWired("scrivere le macro");
            if (bank.Length > MacroLen) throw new AulaException("Le macro superano lo spazio disponibile (10240 byte).");
            byte[] old = ReadMacros();
            Store.SaveBackup("macro", old);
            WiredWrite(0x05, 0, bank);
            Thread.Sleep(100);
            byte[] back = ReadMacros();
            if (!Same(back, bank, bank.Length))
            {
                WiredWrite(0x05, 0, old);
                throw new AulaException("Verifica delle macro fallita: è stata ripristinata la versione precedente.");
            }
        }

        // ------------------------------------------------------------------ utilità

        private static byte[] Pad(byte[] b, int len)
        {
            if (b.Length == len) return b;
            var r = new byte[len];
            Array.Copy(b, r, Math.Min(b.Length, len));
            return r;
        }

        private static byte[] Take(byte[] b, int len)
        {
            var r = new byte[len];
            Array.Copy(b, r, Math.Min(b.Length, len));
            return r;
        }

        public static bool Same(byte[] a, byte[] b, int len)
        {
            if (a == null || b == null || a.Length < len || b.Length < len) return false;
            for (int i = 0; i < len; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static string Hex(byte[] b)
        {
            if (b == null) return "-";
            var sb = new StringBuilder();
            foreach (byte x in b) sb.Append(x.ToString("X2")).Append(' ');
            return sb.ToString().Trim();
        }
    }

    // ---------------------------------------------------------------------- macro

    public class MacroStep
    {
        public const int TypeKey = 0, TypeMod = 1, TypeMouseButton = 2, TypeMouseX = 3, TypeMouseY = 4, TypeWheel = 5;
        public int Type;
        public bool Press;
        public int Delay;   // ms (20 bit) - unità presunta in millisecondi
        public byte Code;
    }

    public class Macro
    {
        public string Name = "";
        public List<MacroStep> Steps = new List<MacroStep>();
    }

    public static class MacroCodec
    {
        public const int NameMax = 30;

        private static int U16(byte[] b, int o) { return b[o] | (b[o + 1] << 8); }

        public static List<Macro> Parse(byte[] blob)
        {
            var list = new List<Macro>();
            if (blob == null || blob.Length < 4) return list;
            int first = U16(blob, 0);
            if (first < 4 || (first % 4) != 0 || first > blob.Length) return list;
            int count = first / 4;
            for (int i = 0; i < count; i++)
            {
                int off = U16(blob, i * 4);
                int len = U16(blob, i * 4 + 2);
                if (off < 4 || len == 0 || off + len > blob.Length) break;
                int nameBytes = blob[off];
                if (1 + nameBytes > len) break;
                var m = new Macro();
                m.Name = Encoding.Unicode.GetString(blob, off + 1, nameBytes - (nameBytes % 2));
                int p = off + 1 + nameBytes;
                int end = off + len;
                while (p + 4 <= end)
                {
                    byte b0 = blob[p], b1 = blob[p + 1], b2 = blob[p + 2], b3 = blob[p + 3];
                    var s = new MacroStep();
                    s.Press = (b0 & 0x80) != 0;
                    s.Type = (b0 >> 4) & 0x07;
                    s.Delay = ((b0 & 0x0F) << 16) | (b1 << 8) | b2;
                    s.Code = b3;
                    m.Steps.Add(s);
                    p += 4;
                }
                list.Add(m);
            }
            return list;
        }

        public static byte[] Encode(List<Macro> macros)
        {
            if (macros.Count == 0) return new byte[4];
            var records = new List<byte[]>();
            foreach (var m in macros)
            {
                string name = m.Name ?? "";
                if (name.Length > NameMax) name = name.Substring(0, NameMax);
                byte[] nb = Encoding.Unicode.GetBytes(name);
                var rec = new byte[1 + nb.Length + 4 * m.Steps.Count];
                rec[0] = (byte)nb.Length;
                Array.Copy(nb, 0, rec, 1, nb.Length);
                int p = 1 + nb.Length;
                foreach (var s in m.Steps)
                {
                    int d = Math.Max(0, Math.Min(0xFFFFF, s.Delay));
                    bool pressCapable = s.Type == MacroStep.TypeKey || s.Type == MacroStep.TypeMod || s.Type == MacroStep.TypeMouseButton;
                    rec[p] = (byte)(((s.Type & 0x07) << 4) | ((d >> 16) & 0x0F) | (s.Press && pressCapable ? 0x80 : 0));
                    rec[p + 1] = (byte)((d >> 8) & 0xFF);
                    rec[p + 2] = (byte)(d & 0xFF);
                    rec[p + 3] = s.Code;
                    p += 4;
                }
                records.Add(rec);
            }
            int header = 4 * records.Count;
            int size = header;
            foreach (var r in records) size += r.Length;
            if (size > AulaKeyboard.MacroLen)
                throw new AulaException("Le macro occupano " + size + " byte, oltre il limite di 10240.");
            if (size > 0xFFFF) throw new AulaException("Macro troppo grandi");
            var blob = new byte[size];
            int off = header;
            for (int i = 0; i < records.Count; i++)
            {
                blob[i * 4] = (byte)(off & 0xFF);
                blob[i * 4 + 1] = (byte)(off >> 8);
                blob[i * 4 + 2] = (byte)(records[i].Length & 0xFF);
                blob[i * 4 + 3] = (byte)(records[i].Length >> 8);
                Array.Copy(records[i], 0, blob, off, records[i].Length);
                off += records[i].Length;
            }
            return blob;
        }
    }

    // ---------------------------------------------------------------------- backup e profili

    public static class Store
    {
        public static string Root
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "F99ProManager");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string BackupDir
        {
            get
            {
                string d = Path.Combine(Root, "backup");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        public static string OriginalProfile
        {
            get { return Path.Combine(Root, "originale.f99"); }
        }

        public static void SaveBackup(string name, byte[] data)
        {
            try
            {
                string file = Path.Combine(BackupDir, DateTime.Now.ToString("yyyyMMdd_HHmmss_fff") + "_" + name + ".bin");
                File.WriteAllBytes(file, data);
            }
            catch
            {
                // un backup non riuscito non deve bloccare l'operazione
            }
        }
    }

    public class Profile
    {
        public byte[] Config;
        public byte[][] Matrix = new byte[4][];
        public byte[] Rgb;
        public byte[] Macros;

        public void Save(string path)
        {
            var sb = new StringBuilder();
            sb.AppendLine("F99PROMANAGER-PROFILE 1");
            sb.AppendLine("saved=" + DateTime.Now.ToString("s"));
            if (Config != null) sb.AppendLine("config=" + Convert.ToBase64String(Config));
            for (int l = 0; l < 4; l++)
                if (Matrix[l] != null) sb.AppendLine("matrix" + l + "=" + Convert.ToBase64String(Matrix[l]));
            if (Rgb != null) sb.AppendLine("rgb=" + Convert.ToBase64String(Rgb));
            if (Macros != null) sb.AppendLine("macros=" + Convert.ToBase64String(Macros));
            File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
        }

        public static Profile Load(string path)
        {
            string[] lines = File.ReadAllLines(path);
            if (lines.Length == 0 || !lines[0].StartsWith("F99PROMANAGER-PROFILE"))
                throw new AulaException("Il file non è un profilo F99 Pro Manager.");
            var p = new Profile();
            foreach (string raw in lines)
            {
                int eq = raw.IndexOf('=');
                if (eq <= 0) continue;
                string key = raw.Substring(0, eq).Trim();
                string val = raw.Substring(eq + 1).Trim();
                if (key == "saved") continue;
                byte[] data = Convert.FromBase64String(val);
                if (key == "config" && data.Length == AulaKeyboard.ConfigLen) p.Config = data;
                else if (key == "rgb" && data.Length == AulaKeyboard.RgbLen) p.Rgb = data;
                else if (key == "macros" && data.Length <= AulaKeyboard.MacroLen) p.Macros = data;
                else if (key.StartsWith("matrix") && data.Length == AulaKeyboard.MatrixLen)
                {
                    int l;
                    if (int.TryParse(key.Substring(6), out l) && l >= 0 && l < 4) p.Matrix[l] = data;
                }
            }
            return p;
        }
    }
}
