// O Monitor do servidor como app do AMS2 Hub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle("AMS2 Hub: Monitor do servidor")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("1.1.0.0")]

class AppMonitor : App
{
    readonly MonitorServidor m;
    public AppMonitor(Parte p) { m = new MonitorServidor(Path.Combine(p.Raiz, @"dados\servidor"), p.ExeServidor, delegate { return Comum.Campo(p.PastaServidor, "sleepActive"); }); }
    public override bool Ativo { get { return m.Ligado; } }
    public override object Estado() { return new { on = m.Ligado, texto = m.Estado, erro = m.Erro }; }
    public override void Liga() { m.Liga(); }
    public override void Desliga() { m.Desliga(); }
    public override object Pede(string p, bool post, Dictionary<string, object> d) { if (p == "corridas") return m.Corridas(); throw new Aviso("Não encontrado."); }

    [STAThread]
    static void Main(string[] a) { Parte.Roda("monitor", 3, a, delegate(Parte p) { return new AppMonitor(p); }); }
}
