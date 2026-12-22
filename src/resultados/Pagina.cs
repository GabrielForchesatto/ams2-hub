// A página de resultados fora do hub: na rede de casa (só leitura) ou numa pasta pronta para hospedar.
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

/// <summary>O que fica em resultados.json, na pasta do hub.</summary>
class Ajustes
{
    /// <summary>pc: só no hub. rede: também em endereco:porta. site: também grava a pasta_site.</summary>
    public string ver = "pc", titulo = "Campeonato AMS2", endereco = "0.0.0.0", pasta_site = "", arquivo = "";
    public int porta = 8800, pole = 1, volta = 1; public int[] pontos = { 25, 18, 15, 12, 10, 8, 6, 4, 2, 1 };

    public static Ajustes Le(string arq)
    {
        Ajustes a = null; if (File.Exists(arq)) try { a = new JavaScriptSerializer().Deserialize<Ajustes>(File.ReadAllText(arq, Encoding.UTF8)); } catch (Exception x) { throw new Aviso("O resultados.json tem um erro e não foi lido: " + x.Message); }
        a = a ?? new Ajustes(); a.Confere(); return a;
    }
    public void Confere()
    {
        titulo = Regex.Replace(titulo ?? "", "\\s+", " ").Trim(); if (titulo.Length == 0) titulo = "Campeonato AMS2"; if (titulo.Length > 80) titulo = titulo.Substring(0, 80); pasta_site = (pasta_site ?? "").Trim().Trim('"'); arquivo = (arquivo ?? "").Trim(); endereco = (endereco ?? "").Trim();
        IPAddress ip; if (ver != "pc" && ver != "rede" && ver != "site") throw new Aviso("Em resultados.json, ver precisa ser pc, rede ou site.");
        if (pontos == null || pontos.Length == 0 || pontos.Concat(new[] { pole, volta }).Any(p => p < 0 || p > 999)) throw new Aviso("Os pontos vão de 0 a 999.");
        if (porta < 1 || porta > 65535 || !IPAddress.TryParse(endereco, out ip)) throw new Aviso("Em resultados.json, endereco precisa ser um IP e porta um número de 1 a 65535.");
        if (ver == "site" && (pasta_site.Length == 0 || pasta_site.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(pasta_site))) throw new Aviso("Escolha a pasta do site.");
    }
    public string Texto()
    {
        JavaScriptSerializer j = new JavaScriptSerializer(); Func<object, string> s = o => j.Serialize(o);
        return "{\r\n  \"ver\": " + s(ver) + ",\r\n  \"titulo\": " + s(titulo) + ",\r\n  \"pontos\": " + s(pontos).Replace(",", ", ") + ",\r\n  \"pole\": " + pole + ",\r\n  \"volta\": " + volta + ",\r\n  \"endereco\": " + s(endereco) + ",\r\n  \"porta\": " + porta + ",\r\n  \"pasta_site\": " + s(pasta_site) + ",\r\n  \"arquivo\": " + s(arquivo) + "\r\n}\r\n";
    }
}

class Pagina
{
    const string Marca = "<!-- Resultados do AMS2 Hub -->";
    readonly string web; TcpListener ouvinte; string onde = ""; volatile string html = "", dados = "";
    public Pagina(string pastaWeb) { web = pastaWeb; }

    /// <summary>Prepara a página e o arquivo de dados com o que há agora.</summary>
    public void Monta(string json, string titulo)
    {
        string js = File.ReadAllText(Path.Combine(web, "resultados.js"), Encoding.UTF8), t = File.ReadAllText(Path.Combine(web, "pagina-resultados.html"), Encoding.UTF8);
        // Dentro de um script, "</" e estes dois separadores precisam ir escapados.
        dados = "window.DADOS=" + json.Replace("</", "<\\/").Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029") + ";\n";
        html = t.Replace("%MARCA%", Marca).Replace("%TITULO%", WebUtility.HtmlEncode(titulo)).Replace("%VERSAO%", DateTime.UtcNow.Ticks.ToString("x")).Replace("/*resultados.js*/", js);
    }

    public void Grava(string pasta)
    {
        try
        {
            Directory.CreateDirectory(pasta); string i = Path.Combine(pasta, "index.html"); if (File.Exists(i) && !File.ReadAllText(i, Encoding.UTF8).Contains(Marca)) throw new Aviso("A pasta do site já tem uma página de outro site. Escolha uma pasta vazia.");
            Corridas.Troca(Path.Combine(pasta, "dados.js"), dados); Corridas.Troca(i, html);
        }
        catch (UnauthorizedAccessException) { throw new Aviso("O Windows não deixou gravar em " + pasta + "."); }
        catch (IOException x) { throw new Aviso("Não consegui gravar o site em " + pasta + ". " + x.Message); }
        catch (NotSupportedException) { throw new Aviso("O caminho da pasta do site não é válido."); }
    }

    // ------------------------------------------------------------------ na rede: só entrega a página e os dados, nada mais
    public bool NaRede { get { return ouvinte != null; } }
    public void Ouve(string endereco, int porta)
    {
        string novo = endereco + ":" + porta; if (ouvinte != null && onde == novo) return; Para();
        TcpListener l = new TcpListener(IPAddress.Parse(endereco), porta); try { l.Start(20); } catch (SocketException) { throw new Aviso("A porta " + porta + " já está em uso neste PC. Mude a porta em resultados.json."); }
        ouvinte = l; onde = novo; Thread t = new Thread(delegate() { while (true) { TcpClient c; try { c = l.AcceptTcpClient(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(delegate { Responde(c); }); } }); t.IsBackground = true; t.Start();
    }
    public void Para() { if (ouvinte == null) return; ouvinte.Stop(); ouvinte = null; }

    void Responde(TcpClient c)
    {
        try
        {
            using (c)
            {
                c.ReceiveTimeout = c.SendTimeout = 5000; NetworkStream s = c.GetStream(); byte[] b = new byte[4096]; int n = 0; string pedido = "";
                while (n < b.Length) { int k = s.Read(b, n, b.Length - n); if (k <= 0) break; n += k; pedido = Encoding.ASCII.GetString(b, 0, n); if (pedido.Contains("\r\n\r\n")) break; }
                Match m = Regex.Match(pedido, "^(GET|HEAD) (/[^ ?]*)(\\?[^ ]*)? HTTP/1\\.[01]\r\n"); string corpo = "", tipo = "text/plain; charset=utf-8", st = "200 OK";
                if (!m.Success) st = "400 Bad Request"; else if (m.Groups[2].Value == "/" || m.Groups[2].Value == "/index.html") { corpo = html; tipo = "text/html; charset=utf-8"; } else if (m.Groups[2].Value == "/dados.js") { corpo = dados; tipo = "text/javascript; charset=utf-8"; } else { st = "404 Not Found"; corpo = "Nada aqui."; }
                byte[] r = Encoding.UTF8.GetBytes(corpo), h = Encoding.ASCII.GetBytes("HTTP/1.1 " + st + "\r\nContent-Type: " + tipo + "\r\nContent-Length: " + r.Length + "\r\nCache-Control: no-cache\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nContent-Security-Policy: default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:\r\nConnection: close\r\n\r\n");
                s.Write(h, 0, h.Length); if (!m.Success || m.Groups[1].Value == "GET") s.Write(r, 0, r.Length); s.Flush(); c.Client.Shutdown(SocketShutdown.Send);
                try { while (s.Read(b, 0, b.Length) > 0) { } } catch (IOException) { }
            }
        }
        catch (Exception) { } // quem pediu desistiu
    }

    /// <summary>O endereço deste PC na rede de casa.</summary>
    public static string Endereco(string endereco, int porta)
    {
        if (endereco == "0.0.0.0")
            endereco = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => u.Address.ToString()).FirstOrDefault() ?? "localhost";
        return "http://" + endereco + ":" + porta;
    }
}
