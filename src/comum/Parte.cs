// Base comum: cada app do hub é um programa próprio que atende só este PC (localhost), numa porta própria.
// O hub abre o app quando precisa dele. Trocar ou fechar um app não mexe nos outros.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

/// <summary>Erro com um texto que a pessoa pode ler.</summary>
class Aviso : Exception { public Aviso(string m) : base(m) { } }

static class Comum
{
    public static string Arg(string[] a, string n) { int i = Array.IndexOf(a, n); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    /// <summary>Chave que a tela manda em cada pedido. Fica guardada para continuar valendo quando o hub ou um app reabre.</summary>
    public static string Chave(int portaHub)
    {
        string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AMS2Hub"), a = Path.Combine(p, "chave-" + portaHub + ".txt"); Directory.CreateDirectory(p);
        for (int i = 0; ; i++)
        {
            try
            {
                if (File.Exists(a)) { string s = File.ReadAllText(a).Trim(); if (Regex.IsMatch(s, "^[0-9a-f]{32}$")) return s; File.Delete(a); }
                using (StreamWriter w = new StreamWriter(new FileStream(a, FileMode.CreateNew, FileAccess.Write, FileShare.None))) { string s = Guid.NewGuid().ToString("N"); w.Write(s); w.Close(); return s; }
            }
            catch (IOException) { if (i > 20) throw; Thread.Sleep(50); } // outro app está criando ao mesmo tempo
        }
    }

    public static bool Existe(string mutex) { Mutex m; if (!Mutex.TryOpenExisting(mutex, out m)) return false; m.Dispose(); return true; }
    public static bool Rodando(string processo) { Process[] p = Process.GetProcessesByName(processo); foreach (Process x in p) x.Dispose(); return p.Length > 0; }

    /// <summary>Um valor do server.cfg do servidor dedicado.</summary>
    public static string Campo(string pastaServidor, string nome)
    {
        try { Match m = Regex.Match(File.ReadAllText(Path.Combine(pastaServidor, "server.cfg"), Encoding.UTF8), "^[ \\t]*" + nome + "[ \\t]*:[ \\t]*(?:\"([^\"\\r\\n]*)\"|([^\\s,/]+))", RegexOptions.Multiline); return m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value; }
        catch (IOException) { return ""; }
    }

    public static void Envia(HttpListenerContext c, int st, string tipo, byte[] b, string cache = "no-store")
    {
        try { c.Response.StatusCode = st; c.Response.ContentType = tipo; c.Response.Headers["X-Content-Type-Options"] = "nosniff"; c.Response.Headers["X-Frame-Options"] = "SAMEORIGIN"; c.Response.Headers["Cache-Control"] = cache; c.Response.ContentLength64 = b.Length; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close(); } catch (Exception) { }
    }
    public static void Json(HttpListenerContext c, int st, object o) { JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = 1 << 26; Envia(c, st, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(js.Serialize(o))); }
    public static Dictionary<string, object> Corpo(HttpListenerContext c) { using (StreamReader r = new StreamReader(c.Request.InputStream, Encoding.UTF8)) return new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.ReadToEnd()) ?? new Dictionary<string, object>(); }
    public static string S(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) ? o as string : null; }
    public static bool B(Dictionary<string, object> d, string k) { object o; return d != null && d.TryGetValue(k, out o) && o is bool && (bool)o; }
    public static readonly object Ok = new { ok = true };

    public static void AnotaErros(string raiz, string nome)
    {
        AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
        {
            try { string d = Path.Combine(raiz, "dados"); Directory.CreateDirectory(d); File.AppendAllText(Path.Combine(d, "erros.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + nome + "  " + e.ExceptionObject + "\r\n", Encoding.UTF8); } catch (Exception) { }
        };
    }
}

/// <summary>O que cada app precisa saber fazer para o hub.</summary>
abstract class App
{
    /// <summary>Ouvindo ou gravando: enquanto isso, o programa não fecha por falta de uso.</summary>
    public virtual bool Ativo { get { return false; } }
    public abstract object Estado();
    public virtual void Liga() { }
    public virtual void Desliga() { }
    public virtual object Pede(string p, bool post, Dictionary<string, object> d) { throw new Aviso("Não encontrado."); }
    /// <summary>Para quem responde por conta própria (os Incidentes). Devolve true se respondeu.</summary>
    public virtual bool Bruto(HttpListenerContext c, string p) { return false; }
}

class Parte
{
    public readonly string Nome, Raiz, Chave, PastaServidor, ExeServidor; public readonly int Porta, PortaHub; public readonly string[] Args;
    readonly HttpListener http = new HttpListener(); App app; DateTime uso = DateTime.UtcNow; int ocupados; volatile bool fim;

    Parte(string nome, int desvio, string[] a)
    {
        Nome = nome; Args = a; Raiz = Comum.Arg(a, "--pasta") ?? Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
        PortaHub = int.Parse(Comum.Arg(a, "--porta") ?? "8793"); Porta = PortaHub + desvio; Chave = Comum.Chave(PortaHub);
        PastaServidor = Comum.Arg(a, "--servidor") ?? @"C:\Program Files (x86)\Steam\steamapps\common\Automobilista 2 - Dedicated Server"; ExeServidor = Comum.Arg(a, "--exe-servidor") ?? "DedicatedServerCmd";
    }

    public static void Roda(string nome, int desvio, string[] a, Func<Parte, App> cria)
    {
        Parte p = new Parte(nome, desvio, a); Comum.AnotaErros(p.Raiz, nome); bool meu;
        using (Mutex m = new Mutex(true, "AMS2Hub-" + p.PortaHub + "-" + nome, out meu))
        {
            // Se o anterior está fechando (troca de versão), espera ele sair.
            if (!meu) try { meu = m.WaitOne(3000); } catch (AbandonedMutexException) { meu = true; }
            if (!meu) return;
            try { p.Executa(cria); } finally { m.ReleaseMutex(); }
        }
    }

    void Executa(Func<Parte, App> cria)
    {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        app = cria(this); http.Prefixes.Add("http://localhost:" + Porta + "/"); http.Start(); Thread t = new Thread(Ouve); t.IsBackground = true; t.Start();
        DateTime comHub = DateTime.UtcNow;
        while (!fim)
        {
            Thread.Sleep(500); if (Comum.Existe("AMS2Hub-" + PortaHub)) comHub = DateTime.UtcNow;
            if (ocupados > 0) continue;
            if (!app.Ativo && (DateTime.UtcNow - uso).TotalMinutes > 10) break; // ninguém está usando: devolve a memória
            // Sem o hub, só continua enquanto houver servidor ligado.
            if ((DateTime.UtcNow - comHub).TotalMinutes > 2 && !Comum.Rodando(ExeServidor)) break;
        }
        Thread.Sleep(200); try { http.Stop(); } catch (Exception) { } app.Desliga();
    }

    void Ouve() { while (http.IsListening) { HttpListenerContext c; try { c = http.GetContext(); } catch (Exception) { return; } ThreadPool.QueueUserWorkItem(delegate { Atende(c); }); } }

    void Atende(HttpListenerContext c)
    {
        string p = c.Request.Url.AbsolutePath; bool olhada = p == "/estado"; Interlocked.Increment(ref ocupados);
        try
        {
            if ((c.Request.Headers["Host"] ?? "") != "localhost:" + Porta) { Comum.Json(c, 403, new { erro = "Endereço recusado." }); return; }
            bool chave = c.Request.Headers["X-Hub"] == Chave;
            if (chave && olhada) { Comum.Json(c, 200, app.Estado()); return; }
            if (chave && p == "/sair") { Comum.Json(c, 200, Comum.Ok); fim = true; return; }
            if (app.Bruto(c, p)) return;
            if (!chave) { Comum.Json(c, 403, new { erro = "Recarregue a tela do AMS2 Hub." }); return; }
            bool post = c.Request.HttpMethod == "POST"; Dictionary<string, object> d = post ? Comum.Corpo(c) : null;
            if (post && p == "/ligar") { app.Liga(); Comum.Json(c, 200, app.Estado()); }
            else if (post && p == "/desligar") { app.Desliga(); Comum.Json(c, 200, app.Estado()); }
            else Comum.Json(c, 200, app.Pede(p.Substring(1), post, d));
        }
        catch (Exception x) { Comum.Json(c, 400, new { erro = x is Aviso ? x.Message : "Não deu certo: " + x.Message }); }
        finally { if (!olhada) uso = DateTime.UtcNow; Interlocked.Decrement(ref ocupados); }
    }
}
