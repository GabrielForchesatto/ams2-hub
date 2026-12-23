// O servidor dedicado do AMS2: ligar, parar, senha e registro.
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

class Dedicado
{
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool AttachConsole(uint pid);
    [DllImport("kernel32.dll")] static extern bool FreeConsole();
    [DllImport("kernel32.dll")] static extern bool SetConsoleCtrlHandler(IntPtr rotina, bool ignora);
    [DllImport("kernel32.dll")] static extern bool GenerateConsoleCtrlEvent(uint evento, uint grupo);

    // Lido byte a byte (Latin-1) para devolver o arquivo exatamente como estava, menos a senha.
    static readonly Encoding L1 = Encoding.GetEncoding(28591);
    static readonly Regex LinhaSenha = new Regex("^([ \\t]*password[ \\t]*:[ \\t]*\")([^\"\\r\\n]*)(\")", RegexOptions.Multiline);

    public readonly string Pasta, Nome; readonly string registros;
    public string Estado = "off", Erro = ""; // off, ini, on, parando
    public DateTime Desde; public string Registro; DateTime pedido;
    /// <summary>Chamado quando o servidor deixa de rodar, por qualquer motivo.</summary>
    public Action Fechou = delegate { };
    /// <summary>Chamado quando o hub encontra o servidor já ligado, aberto por fora.</summary>
    public Action Achou = delegate { };

    public Dedicado(string pasta, string exe, string pastaRegistros)
    {
        Pasta = pasta; Nome = exe; registros = pastaRegistros;
        SetConsoleCtrlHandler(IntPtr.Zero, false); // o servidor herda isto: sem a linha, poderia ignorar o Ctrl+C
    }

    string Cfg { get { return Path.Combine(Pasta, "server.cfg"); } }
    string Exe { get { return Path.Combine(Pasta, Nome + ".exe"); } }
    public bool Instalado { get { return File.Exists(Exe) && File.Exists(Cfg); } }
    /// <summary>O que falta para o servidor poder ligar. Vazio = nada. A instalação da Steam vem sem o server.cfg.</summary>
    public string Falta
    {
        get
        {
            if (!File.Exists(Exe)) return "Não achei o servidor dedicado em " + Pasta + ". Ele é um aplicativo separado do jogo: na Steam, abra a Biblioteca, troque Jogos por Ferramentas e instale o Automobilista 2 - Dedicated Server.";
            if (!File.Exists(Cfg)) return "O servidor dedicado está instalado, mas falta o server.cfg. Copie config_sample\\server_game_controlled.cfg para " + Pasta + " e mude o nome para server.cfg.";
            return "";
        }
    }

    Process Acha() { return Process.GetProcessesByName(Nome).FirstOrDefault(); }

    // ------------------------------------------------------------------ server.cfg
    /// <summary>Pilotos no lobby, pela lista que o addon voz_expulsar regrava a cada 10 s. -1 = sem lista.</summary>
    public int Pilotos()
    {
        try
        {
            FileInfo f = new FileInfo(Path.Combine(Pasta, @"lua_output\voz_expulsar\membros.txt")); if (!f.Exists || (DateTime.Now - f.LastWriteTime).TotalSeconds > 25) return pilotos = -1;
            string[] l; using (FileStream s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) l = new StreamReader(s, Encoding.UTF8).ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (l.Length > 0 && l[l.Length - 1].Trim() == "#fim") pilotos = l.Count(x => !x.StartsWith("#") && x.Contains("\t")); // sem o #fim, ainda está gravando
        }
        catch (IOException) { }
        return pilotos;
    }
    int pilotos = -1;
    public string Senha() { Match m = LinhaSenha.Match(File.ReadAllText(Cfg, L1)); return m.Success ? m.Groups[2].Value : ""; }

    public void GravaSenha(string nova)
    {
        nova = nova ?? "";
        string t = File.ReadAllText(Cfg, L1); MatchCollection ms = LinhaSenha.Matches(t);
        if (ms.Count != 1) throw new Aviso("O server.cfg não tem a linha da senha como esperado. Nada foi mudado.");
        if (ms[0].Groups[2].Value == nova) return;
        if (nova.Length > 64) throw new Aviso("Use uma senha de até 64 letras.");
        if (nova.Any(c => c < 32 || c > 126 || c == '"' || c == '\\')) throw new Aviso("Use só letras sem acento, números e símbolos na senha, sem aspas nem barra invertida.");
        string copia = Cfg + ".antes-hub"; if (!File.Exists(copia)) File.Copy(Cfg, copia);
        Group g = ms[0].Groups[2]; string tmp = Cfg + ".hub-novo";
        File.WriteAllText(tmp, t.Substring(0, g.Index) + nova + t.Substring(g.Index + g.Length), L1);
        File.Replace(tmp, Cfg, null);
    }

    // ------------------------------------------------------------------ ligar e parar
    public void Liga(string senha)
    {
        if (!Instalado) throw new Aviso(Falta);
        if (Estado != "off" || Acha() != null) throw new Aviso("O servidor já está ligado.");
        if (senha != null) GravaSenha(senha);
        // Os addons gravam em lua_output\<nome>, e o servidor não consegue criar essa pasta.
        foreach (string a in new[] { "voz_expulsar", "sms_incidents" }) if (Directory.Exists(Path.Combine(Pasta, "lua", a))) try { Directory.CreateDirectory(Path.Combine(Pasta, "lua_output", a)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        Directory.CreateDirectory(registros);
        foreach (FileInfo f in new DirectoryInfo(registros).GetFiles("*.log").OrderByDescending(x => x.Name).Skip(9)) try { f.Delete(); } catch (IOException) { }
        Registro = Path.Combine(registros, DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + ".log");
        // Pelo cmd, com a saída indo direto para o arquivo: assim o servidor continua mesmo se o hub fechar.
        ProcessStartInfo i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /s /c \"\"" + Exe + "\" > \"" + Registro + "\" 2>&1\"");
        i.WorkingDirectory = Pasta; i.UseShellExecute = false; i.CreateNoWindow = true;
        Normal(delegate { using (Process.Start(i)) { } });
        Erro = ""; Estado = "ini"; pedido = DateTime.Now;
    }

    /// <summary>O hub roda com prioridade baixa e os programas que ele abre herdariam isso.</summary>
    public static void Normal(Action a)
    {
        Process eu = Process.GetCurrentProcess(); ProcessPriorityClass antes = eu.PriorityClass;
        try { eu.PriorityClass = ProcessPriorityClass.Normal; a(); } finally { eu.PriorityClass = antes; }
    }

    public void Para()
    {
        Process p = Acha(); if (p == null) return;
        Estado = "parando";
        Thread t = new Thread(delegate() { Encerra(p); }); t.IsBackground = true; t.Start();
    }

    static void Encerra(Process p)
    {
        try
        {
            FreeConsole();
            if (AttachConsole((uint)p.Id))
            {
                SetConsoleCtrlHandler(IntPtr.Zero, true); GenerateConsoleCtrlEvent(0, 0); Thread.Sleep(500);
                FreeConsole(); SetConsoleCtrlHandler(IntPtr.Zero, false);
            }
            if (!p.WaitForExit(10000)) p.Kill();
        }
        catch (InvalidOperationException) { } // já tinha fechado
        catch (Win32Exception) { }
    }

    /// <summary>Uma vez por segundo: vê se o servidor está rodando.</summary>
    public void Tick()
    {
        Process p = Acha(); bool vivo = p != null; double s = (DateTime.Now - pedido).TotalSeconds;
        if (vivo && Estado == "off") { Estado = "on"; Erro = ""; Inicio(p); Achou(); } // aberto por fora do hub
        else if (vivo && Estado == "ini" && s >= 3) { Estado = "on"; Inicio(p); }
        else if (!vivo && Estado == "ini" && s >= 3) { Estado = "off"; Erro = "O servidor fechou logo depois de abrir. Veja o motivo no registro do servidor."; Fechou(); }
        else if (!vivo && Estado == "on") { Estado = "off"; Erro = "O servidor fechou sozinho às " + DateTime.Now.ToString("HH:mm") + "."; Fechou(); }
        else if (!vivo && Estado == "parando") { Estado = "off"; Erro = ""; Fechou(); }
        if (p != null) p.Dispose();
    }
    void Inicio(Process p) { try { Desde = p.StartTime; } catch (Exception) { Desde = DateTime.Now; } }

    public string LeRegistro()
    {
        string a = Registro;
        if (a == null && Directory.Exists(registros)) a = Directory.GetFiles(registros, "*.log").OrderBy(x => x).LastOrDefault();
        if (a == null || !File.Exists(a)) return "";
        using (FileStream f = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            if (f.Length > 24000) f.Seek(-24000, SeekOrigin.End);
            string t = new StreamReader(f, Encoding.UTF8).ReadToEnd(), s = Senha();
            return s.Length > 0 ? t.Replace(s, "(senha)") : t;
        }
    }
}
