// Monitor de rede: pinga modem, provedor e internet uma vez por segundo e anota as quedas do Steam e do Discord.
// Mesmo formato de arquivo do MonitorRede avulso (repositório ams2-network-monitor).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

class MonitorRede
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture; static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    const string Hora = "yyyy-MM-dd HH:mm:ss", WarpCli = @"C:\Program Files\Cloudflare\Cloudflare WARP\warp-cli.exe";
    readonly string pasta; Thread t; volatile bool sair; public volatile string Estado = "Desligado"; public volatile string Erro = "";

    /// <summary>O MonitorRede avulso usa o mesmo nome, para os dois não gravarem juntos. Só o teste muda.</summary>
    public static string NomeUnico = @"Local\MonitorRedeAMS2";
    public MonitorRede(string pastaDados) { pasta = pastaDados; Directory.CreateDirectory(pasta); }
    public bool Ligado { get { return t != null && t.IsAlive && !sair; } }
    public void Liga() { if (Ligado) return; if (t != null) t.Join(6000); sair = false; Erro = ""; Estado = "Gravando"; t = new Thread(Roda); t.IsBackground = true; t.Start(); }
    public void Desliga() { sair = true; Estado = "Desligado"; if (t != null) t.Join(3000); }

    void Linha(string s) { File.AppendAllText(Path.Combine(pasta, DateTime.Now.ToString("yyyy-MM-dd") + ".log"), s + "\r\n", Utf8); }

    static string Saida(string exe, string args)
    {
        ProcessStartInfo i = new ProcessStartInfo(exe, args); i.UseShellExecute = false; i.CreateNoWindow = true; i.RedirectStandardOutput = true;
        using (Process p = Process.Start(i)) { Task<string> s = p.StandardOutput.ReadToEndAsync(); if (!p.WaitForExit(8000)) { try { p.Kill(); } catch (Exception) { } return ""; } return s.Result; }
    }
    static string Primeiro(string exe, string args, string rx, string padrao)
    {
        try { Match m = Regex.Match(Saida(exe, args), rx, RegexOptions.Multiline); return m.Success ? m.Groups[1].Value : padrao; } catch (Exception) { return padrao; }
    }
    /// <summary>No modo proxy, o WARP responde 0.0.0.0, que não dá para pingar: usa o endereço conhecido.</summary>
    static string PontaDoWarp() { if (!File.Exists(WarpCli)) return ""; string p = Primeiro(WarpCli, "tunnel stats", @"Endpoints: (\d+\.\d+\.\d+\.\d+)", ""); return p.Length == 0 || p.StartsWith("0.") ? "162.159.198.2" : p; }
    /// <summary>O modem ou roteador: a saída da placa de rede em uso. Vazio = não achou.</summary>
    static string Modem()
    {
        foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
            if (n.OperationalStatus == OperationalStatus.Up && (n.NetworkInterfaceType == NetworkInterfaceType.Ethernet || n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211))
                foreach (GatewayIPAddressInformation g in n.GetIPProperties().GatewayAddresses) if (g.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && g.Address.ToString() != "0.0.0.0") return g.Address.ToString();
        return "";
    }
    /// <summary>Um destino com problema conta como sem resposta e não para a gravação dos outros.</summary>
    static async Task<PingReply> Testa(Ping p, string destino) { try { return await p.SendPingAsync(destino, 1000).ConfigureAwait(false); } catch (Exception) { return null; } }
    static bool WarpLigado() { return NetworkInterface.GetAllNetworkInterfaces().Any(n => n.Name == "CloudflareWARP" && n.OperationalStatus == OperationalStatus.Up); }

    class Conta { public int N, Perdas; public long Soma, Max; }
    /// <summary>Um arquivo de log de outro programa: devolve só as linhas novas.</summary>
    class Cauda
    {
        readonly string arq; long pos;
        public Cauda(string a) { arq = a; pos = File.Exists(a) ? new FileInfo(a).Length : 0; }
        public string[] Novas()
        {
            try
            {
                if (!File.Exists(arq)) return new string[0]; long n = new FileInfo(arq).Length; if (n < pos) pos = 0; if (n == pos) return new string[0];
                using (FileStream f = new FileStream(arq, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { f.Seek(pos, SeekOrigin.Begin); string s = new StreamReader(f).ReadToEnd(); pos = n; return Regex.Split(s, "\r?\n"); }
            }
            catch (IOException) { return new string[0]; }
        }
    }

    void Roda()
    {
        using (Mutex m = new Mutex(false, NomeUnico))
        {
            bool meu = false; try { meu = m.WaitOne(0); } catch (AbandonedMutexException) { meu = true; }
            try
            {
                if (!meu) { Erro = "O MonitorRede avulso já está gravando. Pare ele com o parar.bat e tente de novo."; return; }
                Grava();
            }
            catch (Exception x) { Erro = "A gravação parou: " + x.Message; }
            finally { if (meu) m.ReleaseMutex(); sair = true; Estado = "Desligado"; }
        }
    }

    void Grava()
    {
        // Segundo salto da rota, normalmente o primeiro equipamento do provedor. Se o tracert não achar, esse destino fica de fora.
        string provedor = Primeiro("tracert.exe", "-d -h 2 -w 800 1.1.1.1", @"^\s*2\s.*?(\d+\.\d+\.\d+\.\d+)\s*$", "");
        // Com o WARP ligado, o ping ao provedor passa pelo túnel e não responde; o servidor do WARP toma o lugar dele.
        string[] nomes = { "modem", "provedor", "warp", "cloudflare", "google" }; Dictionary<string, string> alvo = new Dictionary<string, string>();
        alvo["modem"] = Modem(); alvo["provedor"] = provedor; alvo["warp"] = PontaDoWarp(); alvo["cloudflare"] = "1.1.1.1"; alvo["google"] = "8.8.8.8";
        bool warp = WarpLigado(); DateTime olhada = DateTime.Now;
        Cauda steam = new Cauda(@"C:\Program Files (x86)\Steam\logs\connection_log.txt"), discord = new Cauda(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"discord\logs\renderer_js.log"));
        Dictionary<string, Conta> conta = nomes.ToDictionary(k => k, k => new Conta()); string minuto = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        Linha(DateTime.Now.ToString(Hora) + "  INICIO  alvos: " + string.Join(" ", nomes.Where(k => alvo[k].Length > 0).Select(k => k + "=" + alvo[k])) + "  warp: " + (warp ? "ligado" : "desligado"));
        while (!sair)
        {
            DateTime t0 = DateTime.Now;
            if ((t0 - olhada).TotalSeconds >= 10)
            {
                bool w = WarpLigado(); if (w != warp) { warp = w; if (warp) alvo["warp"] = PontaDoWarp(); Linha(t0.ToString(Hora) + "  WARP    " + (warp ? "ligado" : "desligado")); }
                olhada = t0;
            }
            string[] agora = nomes.Where(k => alvo[k].Length > 0 && !(warp && k == "provedor")).ToArray(); Ping[] pings = agora.Select(k => new Ping()).ToArray();
            Task<PingReply>[] ts = agora.Select((k, i) => Testa(pings[i], alvo[k])).ToArray(); try { Task.WaitAll(ts); } catch (AggregateException) { }
            bool falha = false; List<string> partes = new List<string>();
            for (int i = 0; i < agora.Length; i++)
            {
                Conta c = conta[agora[i]]; c.N++; PingReply r = ts[i].Status == TaskStatus.RanToCompletion ? ts[i].Result : null;
                if (r != null && r.Status == IPStatus.Success) { long ms = r.RoundtripTime; c.Soma += ms; c.Max = Math.Max(c.Max, ms); partes.Add(agora[i] + "=" + ms); if (ms >= 300) falha = true; }
                else { c.Perdas++; partes.Add(agora[i] + "=PERDIDO"); falha = true; }
                pings[i].Dispose();
            }
            if (falha) Linha(t0.ToString(Hora) + "  FALHA   " + string.Join(" ", partes));
            foreach (string l in steam.Novas()) { Match m = Regex.Match(l, @"ConnectionDisconnected\('([^']+)'\)"); if (m.Success) Linha(DateTime.Now.ToString(Hora) + "  STEAM   queda '" + m.Groups[1].Value + "'  | " + l.Trim()); }
            foreach (string l in discord.Novas()) if (l.Contains("GatewaySocket] [WS CLOSED]")) Linha(DateTime.Now.ToString(Hora) + "  DISCORD queda | " + l.Trim());
            string a = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            if (a != minuto)
            {
                Linha(minuto + ":00  MINUTO  " + string.Join(" | ", nomes.Select(k => { Conta c = conta[k]; int ok = c.N - c.Perdas; return k + " perdas " + c.Perdas + "/" + c.N + " media " + (ok > 0 ? (c.Soma / ok).ToString() : "-") + " max " + c.Max; })));
                conta = nomes.ToDictionary(k => k, k => new Conta()); minuto = a;
            }
            int resto = 1000 - (int)(DateTime.Now - t0).TotalMilliseconds; if (resto > 0) Thread.Sleep(resto);
        }
    }

    // ------------------------------------------------------------------ resumo
    class Evento { public DateTime T; public string Tipo, Txt; }
    static readonly Regex RxLinha = new Regex(@"^(\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)  (\w+)\s+(.*)$");

    /// <summary>Os últimos 7 dias com gravação.</summary>
    public object Resumo()
    {
        List<Evento> ev = new List<Evento>();
        foreach (string a in Directory.GetFiles(pasta, "*.log").OrderBy(x => x).Reverse().Take(7).Reverse())
            using (FileStream f = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(f, Encoding.UTF8))
            {
                string l; while ((l = r.ReadLine()) != null) { Match m = RxLinha.Match(l); if (!m.Success) continue; Evento e = new Evento(); e.T = DateTime.ParseExact(m.Groups[1].Value, Hora, Inv); e.Tipo = m.Groups[2].Value; e.Txt = m.Groups[3].Value; ev.Add(e); }
            }
        List<Evento> min = ev.Where(e => e.Tipo == "MINUTO").ToList(), disc = ev.Where(e => e.Tipo == "DISCORD").ToList(), falhas = ev.Where(e => e.Tipo == "FALHA").ToList();
        List<Evento> quedas = ev.Where(e => e.Tipo == "STEAM" && Regex.IsMatch(e.Txt, "I/O Operation Failed|Disconnected By Remote Host")).ToList();
        Dictionary<string, int[]> tot = new Dictionary<string, int[]>();
        foreach (Evento e in min) foreach (Match m in Regex.Matches(e.Txt, @"(\w+) perdas (\d+)/(\d+)")) { int[] v; if (!tot.TryGetValue(m.Groups[1].Value, out v)) tot[m.Groups[1].Value] = v = new int[2]; v[0] += int.Parse(m.Groups[2].Value); v[1] += int.Parse(m.Groups[3].Value); }
        Dictionary<string, string> nome = new Dictionary<string, string>(); nome["modem"] = "Modem"; nome["provedor"] = "Provedor"; nome["warp"] = "Cloudflare WARP"; nome["cloudflare"] = "Cloudflare"; nome["google"] = "Google";
        return new
        {
            minutos = min.Count, de = ev.Count == 0 ? "" : ev[0].T.ToString("dd/MM, HH:mm"), ate = ev.Count == 0 ? "" : ev[ev.Count - 1].T.ToString("dd/MM, HH:mm"), total = quedas.Count,
            quedas = quedas.AsEnumerable().Reverse().Take(30).Select(q => Explica(q, disc, falhas)).ToList(),
            destinos = nome.Where(k => tot.ContainsKey(k.Key) && tot[k.Key][1] > 0).Select(k => new { nome = k.Value, perdidas = tot[k.Key][0], testes = tot[k.Key][1] }).ToList()
        };
    }

    static object Explica(Evento q, List<Evento> disc, List<Evento> falhas)
    {
        bool junto = disc.Any(d => Math.Abs((d.T - q.T).TotalSeconds) <= 60);
        string f = string.Join(" ", falhas.Where(e => (e.T - q.T).TotalSeconds >= -60 && (e.T - q.T).TotalSeconds <= 10).Select(e => e.Txt)), viu, suspeita;
        if (!f.Contains("PERDIDO")) { viu = "Nenhum teste falhou no minuto anterior."; suspeita = "o modem ou a rede do provedor derrubou as conexões sem a internet cair."; }
        else if (f.Contains("modem=PERDIDO")) { viu = "Nem o modem respondeu."; suspeita = "cabo de rede, placa do PC ou o próprio modem."; }
        else if (f.Contains("provedor=PERDIDO") || f.Contains("warp=PERDIDO")) { viu = "O modem respondeu, o provedor não."; suspeita = "a ligação entre o provedor e o modem."; }
        else { viu = "O modem e o provedor responderam, a internet não."; suspeita = "rede do provedor mais adiante."; }
        return new { quando = q.T.ToString("dd/MM, HH:mm:ss"), texto = (junto ? "Steam e Discord caíram juntos. " : "Só o Steam caiu. ") + viu, suspeita = "Suspeita: " + suspeita };
    }
}
