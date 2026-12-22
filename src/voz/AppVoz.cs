// O Expulsar por voz como app do AMS2 Hub.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using AMS2VozExpulsar;

[assembly: AssemblyTitle("AMS2 Hub: Expulsar por voz")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("1.1.0.0")]

class AppVoz : App
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectory(string p);
    Nucleo voz; Control sync; System.Windows.Forms.Timer relogio; Servidor addon; List<Membro> lobby = new List<Membro>();

    public AppVoz(Parte p)
    {
        string pasta = Path.Combine(p.Raiz, "voz"); SetDllDirectory(pasta); if (p.PortaHub != 8793) Nucleo.NomeUnico += "-" + p.PortaHub; ManualResetEvent pronta = new ManualResetEvent(false); Exception erro = null;
        // A voz do Windows e o motor pedem uma thread de interface.
        Thread t = new Thread(delegate()
        {
            try
            {
                sync = new Control(); IntPtr alca = sync.Handle; voz = new Nucleo(pasta, sync); addon = new Servidor(voz.Cfg.PastaTroca);
                relogio = new System.Windows.Forms.Timer(); relogio.Interval = 250; relogio.Tick += delegate { voz.Tick(); List<Membro> l = addon.LerMembrosSeMudou(); if (l != null) lobby = l; }; relogio.Start();
            }
            catch (Exception x) { erro = x; }
            pronta.Set(); if (erro == null) Application.Run();
        });
        t.SetApartmentState(ApartmentState.STA); t.IsBackground = true; t.Start(); pronta.WaitOne(); if (erro != null) throw erro;
    }

    T Na<T>(Func<T> f) { Exception erro = null; T r = default(T); sync.Invoke((Action)delegate { try { r = f(); } catch (Exception x) { erro = x; } }); if (erro != null) throw erro is Aviso ? erro : new Exception(erro.Message, erro); return r; }

    public override bool Ativo { get { return voz.Ligado; } }
    public override void Liga() { Na(delegate { voz.Ligar(); return 0; }); }
    public override void Desliga() { Na(delegate { voz.Desligar(); return 0; }); }
    public override object Estado() { return new { on = voz.Ligado, texto = voz.EstadoEscuta, erro = "" }; }

    public override object Pede(string p, bool post, Dictionary<string, object> d)
    {
        if (!post)
        {
            if (p == "tela") return Na<object>(Tela);
            if (p == "microfones") return new { lista = Microfone.Dispositivos(), atual = Na(() => voz.Cfg.Microfone) };
            if (p == "registro") return new { texto = string.Join("\n", Registro.Ultimas().Reverse().Take(100)) };
            throw new Aviso("Não encontrado.");
        }
        return Na<object>(delegate
        {
            if (p == "microfone") voz.TrocarMicrofone(Comum.S(d, "nome") ?? "");
            else if (p == "simular")
            {
                if (!voz.Ligado) throw new Aviso("Comece a ouvir para testar com os pilotos do lobby.");
                string r = voz.Simular(Comum.S(d, "frase")); Match m = Regex.Match(r, @"^Simulação: expulsaria (.*)\. Nada foi enviado\.$");
                return new { texto = m.Success ? m.Groups[1].Value + " seria expulso." : r.StartsWith("Ouvi (sem comando)") ? "Essa frase não tem o comando. Diga \"Claude, expulsar\" e o nome." : r };
            }
            else if (p == "gravar") voz.Gravar(Comum.S(d, "nick"));
            else if (p == "gravarfim") voz.CancelarGravacao();
            else if (p == "apagarvoz") { voz.Vozes.Apagar(Comum.S(d, "nick")); Registro.Escrever("Gravação apagada: " + Comum.S(d, "nick")); }
            else if (p == "testarvoz") { if (!voz.Ligado) throw new Aviso("Comece a ouvir para testar a voz."); voz.Falar("Teste de voz. Se você está ouvindo, está tudo certo."); }
            else if (p == "abrirconfig") Process.Start("notepad.exe", "\"" + voz.ArqConfig + "\"");
            else if (p == "relerconfig") voz.CarregarConfig();
            else throw new Aviso("Não encontrado.");
            return Comum.Ok;
        });
    }

    object Tela()
    {
        if (voz.Gravacao != null) voz.Gravacao.UltimaVisita = DateTime.Now; Gravando g = voz.Gravacao; bool sinal = addon.AddonAtivo; List<object> l = new List<object>();
        if (sinal && voz.Ligado) foreach (Falavel f in voz.Voc.Pilotos.OrderBy(x => x.M.Nome, StringComparer.CurrentCultureIgnoreCase)) l.Add(new { nome = f.M.Nome, falar = f.Frases, protegido = f.Aviso == "protegido", aviso = f.Aviso, gravada = voz.Vozes.Tem(f.M.Nome) });
        else if (sinal) foreach (Membro m in lobby.OrderBy(x => x.Nome, StringComparer.CurrentCultureIgnoreCase)) l.Add(new { nome = m.Nome });
        return new { on = voz.Ligado, texto = voz.EstadoEscuta, nivel = Math.Round(voz.Nivel, 3), frase = voz.Ligado ? Regex.Replace(voz.Motor.UltimaFrase ?? "", @"\s*\(\d[.,]\d+\)$", "") : "", situacao = voz.Ligado ? voz.Motor.Situacao : "", avisos = voz.Voc.Avisos, sinal = sinal, pilotos = l, gravacao = g == null ? null : new { nick = g.Nick, mensagem = g.Mensagem, erro = g.Erro, pronto = g.Pronto, feitas = g.Falas.Count } };
    }

    [STAThread]
    static void Main(string[] a) { Parte.Roda("voz", 2, a, delegate(Parte p) { return new AppVoz(p); }); }
}
