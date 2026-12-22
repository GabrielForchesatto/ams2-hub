// O Monitor de rede como app do AMS2 Hub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

[assembly: AssemblyTitle("AMS2 Hub: Monitor de rede")]
[assembly: AssemblyProduct("AMS2 Hub")]
[assembly: AssemblyVersion("1.1.0.0")]

class AppRede : App
{
    readonly MonitorRede m;
    public AppRede(Parte p) { if (p.PortaHub != 8793) MonitorRede.NomeUnico += "-" + p.PortaHub; m = new MonitorRede(Path.Combine(p.Raiz, @"dados\rede")); }
    public override bool Ativo { get { return m.Ligado; } }
    public override object Estado() { return new { on = m.Ligado, texto = m.Estado, erro = m.Erro }; }
    public override void Liga() { m.Liga(); }
    public override void Desliga() { m.Desliga(); }
    public override object Pede(string p, bool post, Dictionary<string, object> d) { if (p == "resumo") return m.Resumo(); throw new Aviso("Não encontrado."); }

    [STAThread]
    static void Main(string[] a) { Parte.Roda("rede", 4, a, delegate(Parte p) { return new AppRede(p); }); }
}
