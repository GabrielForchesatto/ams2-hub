// Um app do hub (voz, incidentes, monitores) visto pelo lado do hub: abrir, perguntar o estado, repassar pedidos.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

class Filho
{
    public readonly string Nome, Rotulo; readonly string exe, mutex, args, chave; readonly int porta; readonly object trava = new object();
    /// <summary>Última resposta do app. A dos Incidentes continua valendo depois que ele fecha por falta de uso.</summary>
    public volatile Dictionary<string, object> Ultimo; public volatile string Erro = "";
    /// <summary>Estava ouvindo ou gravando na última vez que respondeu.</summary>
    public volatile bool Ligado;
    DateTime sumiu = DateTime.MinValue, primeira; int tentativas;

    /// <summary>Apps que o hub abre por conta própria, fora do "Ligar junto": o último estado continua na tela quando fecham.</summary>
    public static bool Sozinho(string nome) { return nome == "incidentes" || nome == "resultados"; }

    public Filho(string nome, string rotulo, string arquivo, int portaHub, int desvio, string argumentos, string ch) { Nome = nome; Rotulo = rotulo; exe = arquivo; porta = portaHub + desvio; mutex = "AMS2Hub-" + portaHub + "-" + nome; args = argumentos; chave = ch; }

    public bool Vivo { get { return Comum.Existe(mutex); } }

    HttpWebRequest Pedido(string caminho, string metodo, int espera)
    {
        HttpWebRequest r = (HttpWebRequest)WebRequest.Create("http://localhost:" + porta + caminho); r.Proxy = null; r.Method = metodo; r.Timeout = r.ReadWriteTimeout = espera; r.ServicePoint.Expect100Continue = false; r.Headers["X-Hub"] = chave; return r;
    }

    public Dictionary<string, object> Pede(string caminho, string corpo, int espera)
    {
        HttpWebRequest r = Pedido(caminho, corpo == null ? "GET" : "POST", espera);
        try
        {
            if (corpo != null) { byte[] b = Encoding.UTF8.GetBytes(corpo); r.ContentType = "application/json"; using (Stream s = r.GetRequestStream()) s.Write(b, 0, b.Length); }
            using (WebResponse w = r.GetResponse()) return Le(w);
        }
        catch (WebException x) { if (x.Response == null) throw; using (x.Response) throw new Aviso(Comum.S(Le(x.Response), "erro") ?? "Não deu certo."); }
    }
    static Dictionary<string, object> Le(WebResponse w) { using (StreamReader r = new StreamReader(w.GetResponseStream(), Encoding.UTF8)) return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.ReadToEnd()); }

    /// <summary>Abre o app se ele não estiver aberto e espera ele responder.</summary>
    public void Garante()
    {
        lock (trava)
        {
            DateTime ate = DateTime.UtcNow.AddSeconds(15); Process p = null;
            while (true)
            {
                try { Guarda(Pede("/estado", null, 2000)); return; } catch (WebException) { }
                if (DateTime.UtcNow > ate) throw new Aviso(Rotulo + " não respondeu. Tente de novo em alguns segundos.");
                if (!Vivo && (p == null || p.HasExited))
                {
                    if (p != null) throw new Aviso(Rotulo + " não abriu. O motivo está em dados\\erros.log, na pasta do hub.");
                    if (!File.Exists(exe)) { Thread.Sleep(500); if (!File.Exists(exe)) throw new Aviso("Falta o arquivo " + Path.GetFileName(exe) + " na pasta partes do hub."); }
                    ProcessStartInfo i = new ProcessStartInfo(exe, args); i.UseShellExecute = true; p = Process.Start(i);
                }
                Thread.Sleep(100);
            }
        }
    }

    void Guarda(Dictionary<string, object> e) { Ultimo = e; Ligado = Comum.B(e, "on"); Erro = ""; sumiu = DateTime.MinValue; }

    public void Muda(bool on)
    {
        if (!on && !Vivo) { Ligado = false; Ultimo = null; return; }
        Garante(); Guarda(Pede(on ? "/ligar" : "/desligar", "{}", 30000)); tentativas = 0;
    }

    /// <summary>De tempos em tempos: atualiza o estado e, se o app caiu enquanto estava ligado, abre de novo.</summary>
    public void Olha(bool perguntar)
    {
        if (Vivo) { sumiu = DateTime.MinValue; if (perguntar) try { Guarda(Pede("/estado", null, 1500)); } catch (WebException) { } return; }
        if (!Ligado) { if (!Sozinho(Nome)) Ultimo = null; return; }
        if (sumiu == DateTime.MinValue) { sumiu = DateTime.UtcNow; return; }
        if ((DateTime.UtcNow - sumiu).TotalSeconds < 6) return; // dá tempo de uma troca de versão
        if (tentativas == 0 || (DateTime.UtcNow - primeira).TotalMinutes > 10) { tentativas = 0; primeira = DateTime.UtcNow; }
        if (++tentativas > 3) { Ligado = false; Ultimo = null; Erro = Rotulo + " fechou sozinho várias vezes. O motivo pode estar em dados\\erros.log, na pasta do hub."; return; }
        int n = tentativas; try { Muda(true); } catch (Exception x) { Erro = x.Message; } tentativas = n; sumiu = DateTime.MinValue;
    }

    public void Fecha() { if (!Vivo) return; try { Pede("/sair", "{}", 3000); } catch (Exception) { return; } for (int i = 0; i < 50 && Vivo; i++) Thread.Sleep(100); }

    /// <summary>Repassa um pedido da tela para o app, abrindo o app se for preciso.</summary>
    public void Repassa(HttpListenerContext c, string caminho)
    {
        byte[] corpo = null; if (c.Request.HasEntityBody) { MemoryStream m = new MemoryStream(); c.Request.InputStream.CopyTo(m); corpo = m.ToArray(); }
        if (!Vivo) Garante();
        for (int vez = 0; ; vez++)
        {
            HttpWebRequest r = Pedido(caminho, c.Request.HttpMethod, 120000); if (c.Request.Headers["X-Hub"] == null) r.Headers.Remove("X-Hub");
            bool enviado = false;
            try
            {
                if (corpo != null) { r.ContentType = "application/json"; r.ContentLength = corpo.Length; using (Stream s = r.GetRequestStream()) s.Write(corpo, 0, corpo.Length); } else if (r.Method == "POST") r.ContentLength = 0;
                enviado = true; HttpWebResponse w; try { w = (HttpWebResponse)r.GetResponse(); } catch (WebException x) { if (x.Response == null) throw; w = (HttpWebResponse)x.Response; }
                using (w) { MemoryStream m = new MemoryStream(); w.GetResponseStream().CopyTo(m); Comum.Envia(c, (int)w.StatusCode, w.ContentType, m.ToArray(), w.Headers["Cache-Control"] ?? "no-store"); }
                return;
            }
            // Só repete o que não chegou ao app, ou o que é só leitura: assim nada é gravado duas vezes.
            catch (WebException x) { if (vez > 0 || x.Status == WebExceptionStatus.Timeout || enviado && r.Method != "GET") throw new Aviso(Rotulo + " não respondeu. Tente de novo em alguns segundos."); Garante(); }
        }
    }
}
