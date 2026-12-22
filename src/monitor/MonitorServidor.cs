// Monitor do servidor: 1 linha por segundo enquanto o servidor dedicado roda (mesmo CSV do repositório ams2-server-monitor), e o resumo de cada corrida.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class MonitorServidor
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    const string Cabecalho = "hora,dt_ms,srv_cpu,srv_thread_max,srv_ram_mb,jogo_cpu,pc_cpu,nucleo_max,ram_livre_mb,falhas_pag_s,upload_kbps,download_kbps,ping_roteador,ping_internet";

    readonly string pasta, processo; readonly Func<string> sleep; Thread t; volatile bool sair;
    /// <summary>Desligado, Esperando o servidor ou Gravando.</summary>
    public volatile string Estado = "Desligado"; public volatile string Erro = "";

    public MonitorServidor(string pastaDados, string nomeProcesso, Func<string> sleepActive) { pasta = pastaDados; processo = nomeProcesso; sleep = sleepActive; Directory.CreateDirectory(pasta); }

    public bool Ligado { get { return t != null && t.IsAlive && !sair; } }
    public void Liga() { if (Ligado) return; if (t != null) t.Join(3000); sair = false; Erro = ""; Estado = "Esperando o servidor"; t = new Thread(Roda); t.IsBackground = true; t.Start(); }
    public void Desliga() { sair = true; Estado = "Desligado"; if (t != null) t.Join(3000); }

    void Roda()
    {
        try { while (!sair && !Existe()) Thread.Sleep(500); if (!sair) { Estado = "Gravando"; Grava(); } }
        catch (Exception x) { Erro = "A gravação parou: " + x.Message; }
        finally { sair = true; Estado = "Desligado"; }
    }
    bool Existe() { Process[] p = Process.GetProcessesByName(processo); foreach (Process x in p) x.Dispose(); return p.Length > 0; }

    // ------------------------------------------------------------------ medidas
    class Foto { public int Id; public double Cpu, Ws; public Dictionary<int, double> Th = new Dictionary<int, double>(); }
    static Foto Tira(string nome)
    {
        Process p = Process.GetProcessesByName(nome).FirstOrDefault(); if (p == null) return null;
        using (p)
        {
            try
            {
                Foto f = new Foto(); f.Id = p.Id; f.Cpu = p.TotalProcessorTime.TotalMilliseconds; f.Ws = p.WorkingSet64;
                foreach (ProcessThread h in p.Threads) try { f.Th[h.Id] = h.TotalProcessorTime.TotalMilliseconds; } catch (Exception) { }
                return f;
            }
            catch (Exception) { return null; } // fechou no meio da leitura
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Nucleo { public long Idle, Kernel, User, Dpc, Interrupt; public uint Count; }
    [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int classe, [Out] Nucleo[] d, int tam, out int usado);
    [StructLayout(LayoutKind.Sequential)] class Memoria { public uint Tam = 64, Carga; public ulong Total, Livre, TotalPag, LivrePag, TotalVirt, LivreVirt, Ext; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] Memoria m);
    static Nucleo[] Nucleos() { Nucleo[] n = new Nucleo[Environment.ProcessorCount]; int u; return NtQuerySystemInformation(8, n, n.Length * Marshal.SizeOf(typeof(Nucleo)), out u) == 0 ? n : null; }

    static NetworkInterface Placa(out IPAddress roteador)
    {
        roteador = null; NetworkInterface melhor = null;
        foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback || n.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
            GatewayIPAddressInformation g = n.GetIPProperties().GatewayAddresses.FirstOrDefault(x => x.Address.AddressFamily == AddressFamily.InterNetwork && !x.Address.Equals(IPAddress.Any));
            if (g == null) continue;
            if (melhor == null || n.NetworkInterfaceType == NetworkInterfaceType.Ethernet && melhor.NetworkInterfaceType != NetworkInterfaceType.Ethernet) { melhor = n; roteador = g.Address; }
        }
        return melhor;
    }
    static long Ping(Ping p, IPAddress a, int limite) { if (a == null) return -1; try { PingReply r = p.Send(a, limite); return r.Status == IPStatus.Success ? r.RoundtripTime : -1; } catch (PingException) { return -1; } }
    static string N(double v, int casas) { return Math.Round(v, casas).ToString(Inv); }

    void Grava()
    {
        DateTime inicio = DateTime.Now; string arq = Continua(ref inicio) ?? Path.Combine(pasta, inicio.ToString("yyyy-MM-dd_HHmm") + "_sleep" + sleep() + ".csv");
        IPAddress rot; NetworkInterface placa = Placa(out rot); IPAddress fora = IPAddress.Parse("1.1.1.1");
        PerformanceCounter pag = null; try { pag = new PerformanceCounter("Memory", "Pages Input/sec"); pag.NextValue(); } catch (Exception) { pag = null; }
        Foto s0 = Tira(processo), g0 = Jogo_(); Nucleo[] n0 = Nucleos(); IPInterfaceStatistics r0 = placa == null ? null : placa.GetIPStatistics();
        Stopwatch sw = Stopwatch.StartNew(); double ultimo = 0; bool novo = !File.Exists(arq);
        using (Ping ping = new Ping())
        using (StreamWriter w = new StreamWriter(arq, true, new UTF8Encoding(true)))
        {
            w.AutoFlush = true; if (novo) w.WriteLine(Cabecalho);
            while (!sair)
            {
                double espera = 1000 - (sw.Elapsed.TotalMilliseconds - ultimo); if (espera > 0) Thread.Sleep((int)espera);
                Foto s = Tira(processo); if (s == null) break; Foto g = Jogo_();
                double agora = sw.Elapsed.TotalMilliseconds, dt = agora - ultimo; ultimo = agora;
                string sc = "", st = "", ws = "", gc = "";
                if (s0 != null && s0.Id == s.Id) { sc = N((s.Cpu - s0.Cpu) / dt * 100, 1); double mx = 0, a; foreach (KeyValuePair<int, double> k in s.Th) if (s0.Th.TryGetValue(k.Key, out a)) mx = Math.Max(mx, k.Value - a); st = N(mx / dt * 100, 1); ws = N(s.Ws / 1048576, 0); }
                if (g != null && g0 != null && g.Id == g0.Id) gc = N((g.Cpu - g0.Cpu) / dt * 100, 1);
                s0 = s; g0 = g;
                double tot = 0, max = 0; Nucleo[] n = Nucleos();
                if (n != null && n0 != null) { for (int i = 0; i < n.Length; i++) { double todo = (n[i].Kernel + n[i].User) - (n0[i].Kernel + n0[i].User), uso = todo <= 0 ? 0 : 100 * (1 - (n[i].Idle - n0[i].Idle) / todo); uso = Math.Max(0, Math.Min(100, uso)); tot += uso / n.Length; max = Math.Max(max, uso); } }
                n0 = n; Memoria m = new Memoria(); GlobalMemoryStatusEx(m);
                double up = 0, dn = 0; if (placa != null) { IPInterfaceStatistics r = placa.GetIPStatistics(); up = (r.BytesSent - r0.BytesSent) * 8 / dt; dn = (r.BytesReceived - r0.BytesReceived) * 8 / dt; r0 = r; }
                double pg = 0; if (pag != null) try { pg = pag.NextValue(); } catch (Exception) { }
                w.WriteLine(string.Join(",", new string[] { DateTime.Now.ToString("HH:mm:ss"), N(dt, 0), sc, st, ws, gc, N(tot, 0), N(max, 0), N(m.Livre / 1048576.0, 0), N(pg, 0), N(up, 0), N(dn, 0), Ping(ping, rot, 500).ToString(), Ping(ping, fora, 800).ToString() }));
            }
        }
        if (pag != null) pag.Dispose();
        try { PingDosPilotos(arq, inicio, DateTime.Now); } catch (IOException) { }
    }
    /// <summary>O arquivo desta mesma corrida, se a gravação parou há menos de 2 minutos (o monitor foi trocado ou reaberto).</summary>
    string Continua(ref DateTime inicio)
    {
        FileInfo f = new DirectoryInfo(pasta).GetFiles("*.csv").OrderByDescending(x => x.LastWriteTime).FirstOrDefault(); if (f == null || (DateTime.Now - f.LastWriteTime).TotalMinutes > 2) return null;
        Process p = Process.GetProcessesByName(processo).FirstOrDefault(); if (p == null) return null;
        try { using (p) if (p.StartTime > f.CreationTime.AddSeconds(5)) return null; } catch (Exception) { return null; }
        inicio = f.CreationTime; return f.FullName;
    }
    static Foto Jogo_() { return Tira("AMS2AVX") ?? Tira("AMS2"); }

    /// <summary>O ping do jogo para cada piloto fica no online.log do AMS2, em horário UTC, e some quando o jogo reabre.</summary>
    static void PingDosPilotos(string arq, DateTime de, DateTime ate)
    {
        string log = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"Automobilista 2\log\online.log");
        if (!File.Exists(log) || File.GetLastWriteTime(log) < de) return;
        string a = de.ToUniversalTime().ToString("HH:mm:ss"), b = ate.ToUniversalTime().ToString("HH:mm:ss"); List<int> v = new List<int>();
        Regex rx = new Regex(@"^\[(\d\d:\d\d:\d\d):\d+\].*Ping to member \d+ \(RefId \d+\): (\d+) ms");
        using (FileStream f = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (StreamReader r = new StreamReader(f))
        {
            string l; while ((l = r.ReadLine()) != null)
            {
                if (l.IndexOf("Ping to member", StringComparison.Ordinal) < 0) continue; Match m = rx.Match(l); if (!m.Success) continue; string h = m.Groups[1].Value;
                bool dentro = string.CompareOrdinal(a, b) <= 0 ? string.CompareOrdinal(h, a) >= 0 && string.CompareOrdinal(h, b) <= 0 : string.CompareOrdinal(h, a) >= 0 || string.CompareOrdinal(h, b) <= 0;
                if (dentro) v.Add(int.Parse(m.Groups[2].Value));
            }
        }
        if (v.Count == 0) return; v.Sort(); File.WriteAllText(Path.ChangeExtension(arq, ".pilotos.txt"), v[v.Count / 2] + ";" + v[Math.Max(0, (int)(v.Count * 0.95) - 1)]);
    }

    // ------------------------------------------------------------------ resumo
    public class Corrida
    {
        public string arq, nome; public bool carga; public int segundos, pingPerdido, pingTotal;
        public double? cpu, envio, ping, memoria, pilotos; public List<object[]> minutos = new List<object[]>();
    }
    readonly Dictionary<string, KeyValuePair<long, Corrida>> lidas = new Dictionary<string, KeyValuePair<long, Corrida>>();

    public List<Corrida> Corridas()
    {
        List<Corrida> r = new List<Corrida>();
        foreach (string a in Directory.GetFiles(pasta, "*.csv").OrderByDescending(x => x)) { Corrida c = Le(a); if (c != null && c.segundos >= 60) r.Add(c); }
        return r;
    }

    Corrida Le(string a)
    {
        lock (lidas)
        {
            long tam = new FileInfo(a).Length; KeyValuePair<long, Corrida> k; if (lidas.TryGetValue(a, out k) && k.Key == tam) return k.Value;
            List<string[]> l = new List<string[]>();
            using (FileStream f = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader sr = new StreamReader(f)) { string s; while ((s = sr.ReadLine()) != null) { string[] p = s.Split(','); if (p.Length == 14 && p[0] != "hora") l.Add(p); } }
            if (l.Count == 0) return null;
            Corrida c = new Corrida(); c.arq = Path.GetFileName(a); c.segundos = l.Count; Match d = Regex.Match(c.arq, @"^\d{4}-(\d\d)-(\d\d)_");
            c.nome = (d.Success ? d.Groups[2].Value + "/" + d.Groups[1].Value + ", " : "") + l[0][0].Substring(0, 5) + " a " + l[l.Count - 1][0].Substring(0, 5);
            // Segundos com gente conectada = envio acima de 1,5 Mbps, como no resumo do ams2-server-monitor
            List<string[]> q = l.Where(p => V(p, 10) > 1500).ToList(); c.carga = q.Count > 0; if (!c.carga) q = l;
            c.cpu = Media(q, 2, 1); c.envio = Media(q, 10, 0.001); c.ping = Media(q, 13, 1); c.memoria = Media(q, 8, 1); c.pingTotal = q.Count; c.pingPerdido = q.Count(p => p[13] == "-1");
            string pil = Path.ChangeExtension(a, ".pilotos.txt"); double x; if (File.Exists(pil) && double.TryParse(File.ReadAllText(pil).Split(';')[0], NumberStyles.Float, Inv, out x)) c.pilotos = x;
            string min = null; List<string[]> g = new List<string[]>();
            foreach (string[] p in l.Concat(new string[][] { null })) { string h = p == null ? null : p[0].Substring(0, 5); if (h != min) { if (g.Count > 0) c.minutos.Add(new object[] { min, Media(g, 2, 1) ?? 0, Media(g, 10, 0.001) ?? 0 }); g.Clear(); min = h; } if (p != null) g.Add(p); }
            lidas[a] = new KeyValuePair<long, Corrida>(tam, c); return c;
        }
    }
    static double? V(string[] p, int i) { double v; return double.TryParse(p[i], NumberStyles.Float, Inv, out v) && v >= 0 ? v : (double?)null; }
    static double? Media(IEnumerable<string[]> l, int i, double escala) { List<double> v = l.Select(p => V(p, i)).Where(x => x.HasValue).Select(x => x.Value).ToList(); return v.Count == 0 ? (double?)null : Math.Round(v.Average() * escala, 2); }
}
