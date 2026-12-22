// Os incidentes como app do AMS2 Hub: ativa o addon sms_incidents, muda os ajustes dele e guarda as sessões.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("AMS2 Hub: Incidentes")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("1.0.0.0")]

class AppIncidentes : App
{
    readonly Parte parte; readonly Addon addon; readonly Sessoes sessoes; readonly string pasta; volatile string erro = ""; volatile bool contando;

    public AppIncidentes(Parte p)
    {
        parte = p; addon = new Addon(p.PastaServidor); pasta = Path.Combine(p.Raiz, @"dados\incidentes"); Directory.CreateDirectory(pasta); sessoes = new Sessoes(pasta);
        Thread t = new Thread(Copia); t.IsBackground = true; t.Start();
    }

    /// <summary>De 5 em 5 segundos: vê se o servidor está contando e copia o que o addon gravou de novo.</summary>
    void Copia()
    {
        for (; ; Thread.Sleep(5000))
        {
            try { bool c = addon.Carregado(parte.ExeServidor); sessoes.Copia(addon.Saida); erro = ""; contando = c; } // só depois de copiar: sem contar, o programa pode fechar
            catch (Exception x) { if (x is IOException || x is UnauthorizedAccessException) erro = "Não consegui copiar as sessões para dados\\incidentes. " + x.Message; }
        }
    }

    public override bool Ativo { get { return contando; } }
    public override object Estado() { return new { on = contando, texto = addon.Ativado ? "Ativado" : "Desativado", erro = erro }; }

    /// <summary>A sessão pedida vem no endereço, que o Pede não recebe.</summary>
    public override bool Bruto(HttpListenerContext c, string p)
    {
        if (p != "/sessao" || c.Request.Headers["X-Hub"] != parte.Chave) return false;
        Comum.Json(c, 200, sessoes.Mostra(c.Request.QueryString["id"])); return true;
    }

    public override object Pede(string p, bool post, Dictionary<string, object> d)
    {
        if (!post && p == "tela") { contando = addon.Carregado(parte.ExeServidor); return new { ativo = addon.Ativado, carregado = contando, ajustes = addon.Ajustes(), padrao = Addon.Padrao(), sessoes = sessoes.Lista() }; }
        try
        {
            if (post && p == "ajustes") { addon.Grava(d); return Comum.Ok; }
            if (post && p == "ativar") { addon.Ativa(Comum.B(d, "on")); return Comum.Ok; }
        }
        catch (UnauthorizedAccessException) { throw new Aviso("O Windows não deixou gravar na pasta do servidor. Nada foi mudado."); }
        if (post && p == "planilha") { string a = sessoes.Planilha(Comum.S(d, "id")); Abre(a, "Nenhum programa deste PC abre a planilha. Ela está em " + a + "."); return new { arquivo = a }; }
        if (post && p == "pasta") { Abre(pasta, "Não consegui abrir a pasta " + pasta + "."); return Comum.Ok; }
        throw new Aviso("Não encontrado.");
    }

    void Abre(string o, string falha)
    {
        if (parte.PortaHub != 8793) return; // em teste, não abre janelas
        try { using (Process.Start(new ProcessStartInfo(o) { UseShellExecute = true })) { } } catch (System.ComponentModel.Win32Exception) { throw new Aviso(falha); }
    }

    [STAThread]
    static void Main(string[] a) { Parte.Roda("incidentes", 5, a, delegate(Parte p) { return new AppIncidentes(p); }); }
}
