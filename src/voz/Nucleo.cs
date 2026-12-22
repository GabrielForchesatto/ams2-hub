// O Expulsar por voz dentro do hub: o mesmo miolo do AMS2VozExpulsar, sem ícone nem janela próprios.
// Tudo aqui (menos o laço do áudio) roda na thread da interface do hub.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AMS2VozExpulsar
{
    static class Registro
    {
        static readonly object trava = new object();
        static readonly Queue<string> ultimas = new Queue<string>();
        public static string Arquivo;

        public static void Escrever(string s)
        {
            string l = DateTime.Now.ToString("dd/MM HH:mm:ss") + "  " + s;
            lock (trava)
            {
                ultimas.Enqueue(l);
                while (ultimas.Count > 300) ultimas.Dequeue();
                try { if (Arquivo != null) File.AppendAllText(Arquivo, l + Environment.NewLine, Encoding.UTF8); } catch { }
            }
        }

        public static string[] Ultimas() { lock (trava) return ultimas.ToArray(); }
    }

    /// Separa cada fala do som do microfone (pedaços de ~100 ms), pelo volume.
    sealed class Separador
    {
        const int Taxa = 16000;
        readonly List<short> fala = new List<short>();
        readonly Queue<short[]> antes = new Queue<short[]>();
        double ruido = -1;
        int calibrando = 5, silencio;
        bool falando;
        public Action<short[]> Pronta = s => { };
        public Action<string> Problema = s => { };

        public void Alimentar(byte[] b, int n)
        {
            var s = new short[n / 2];
            Buffer.BlockCopy(b, 0, s, 0, s.Length * 2);
            double media = s.Length == 0 ? 0 : s.Average(x => Math.Abs((int)x));
            if (calibrando > 0) { ruido = ruido < 0 ? media : Math.Min(ruido, media); calibrando--; Guardar(s); return; }
            double lim = Math.Max(ruido * 4, 250);
            if (!falando)
            {
                if (media > lim)
                {
                    falando = true; silencio = 0; fala.Clear();
                    foreach (var a in antes) fala.AddRange(a);
                    fala.AddRange(s);
                }
                else { ruido = media < ruido ? media : Math.Min(ruido * 1.01 + 1, media); Guardar(s); }
                return;
            }
            fala.AddRange(s);
            silencio = media > lim ? 0 : silencio + s.Length;
            if (fala.Count > Taxa * 4) { falando = false; antes.Clear(); Problema("Fala longa demais. Diga só o nome."); return; }
            if (silencio < Taxa * 6 / 10) return; // 0,6 s de silêncio fecha a fala
            falando = false; antes.Clear();
            var r = fala.ToArray();
            var voz = Acustica.CortarSilencio(r);
            if (voz == null || voz.Length < Taxa / 4) { Problema("Curto demais ou baixo demais. Fale de novo."); return; }
            Pronta(r);
        }

        void Guardar(short[] s)
        {
            antes.Enqueue(s);
            while (antes.Count > 3) antes.Dequeue();
        }
    }

    /// Gravação de um nome: a pessoa fala o nome 3 vezes.
    sealed class Gravando
    {
        public string Nick, Mensagem = "Fale o nome agora.";
        public bool Erro, Pronto;
        public readonly List<short[]> Falas = new List<short[]>();
        public DateTime UltimaVisita = DateTime.Now;
    }

    sealed class Nucleo
    {
        public readonly string Pasta, ArqConfig;
        public Config Cfg;
        public Servidor Srv;
        public Motor Motor = new Motor();
        public Vocabulario Voc = new Vocabulario();
        public List<Membro> Membros = new List<Membro>();
        public Vozes Vozes;
        public volatile string EstadoEscuta = "Desligada";
        public volatile float Nivel;
        public bool Ligado { get; private set; }
        public Gravando Gravacao;

        readonly Control sync;
        Reconhecedor rec;
        Escuta escuta;
        volatile Action<byte[], int> captura;
        SpeechSynthesizer voz;
        Thread audio;
        Mutex unico;
        volatile bool sair, falando, reiniciarMic;
        string gramaticaNova, gramaticaAtual;
        DateTime gramaticaPedida;
        Prompt falaAtual;
        long mudoAte;

        /// Nome que impede duas escutas ao mesmo tempo (o AMS2VozExpulsar antigo usa o mesmo). Só o teste muda.
        public static string NomeUnico = "AMS2VozExpulsar_unico";

        public Nucleo(string pasta, Control interfaceDoHub)
        {
            Pasta = pasta; sync = interfaceDoHub;
            ArqConfig = Path.Combine(Pasta, "config.ini");
            Registro.Arquivo = Path.Combine(Pasta, "voz.log");
            Vozes = new Vozes(Path.Combine(Pasta, "vozes"));
            Cfg = Config.Carregar(ArqConfig);
            Srv = new Servidor(Cfg.PastaTroca);
            Motor.Vozes = Vozes;
            Motor.Log = Registro.Escrever;
            Motor.Falar = Falar;
            Motor.ServidorAtivo = () => Srv.AddonAtivo;
            Motor.PedirExpulsao = m => Srv.PedirExpulsao(m);
            Motor.LerResposta = id => Srv.LerResposta(id);
            Motor.DescartarPedido = () => Srv.DescartarPedido();
        }

        public void Ligar()
        {
            if (Ligado) return;
            bool novo;
            unico = new Mutex(true, NomeUnico, out novo);
            if (!novo) { unico.Dispose(); unico = null; throw new Aviso("O AMS2VozExpulsar antigo está aberto. Feche ele pelo ícone perto do relógio e tente de novo."); }
            try
            {
                EstadoEscuta = "Ligando";
                voz = new SpeechSynthesizer();
                var minha = voz;
                voz.SpeakCompleted += (s, e) => sync.BeginInvoke((Action)(() =>
                {
                    if (minha != voz || e.Prompt != falaAtual) return; // uma fala nova já começou
                    Interlocked.Exchange(ref mudoAte, DateTime.Now.AddMilliseconds(300).Ticks);
                    falando = false;
                }));
                rec = new Reconhecedor(Path.Combine(Pasta, "modelo"));
                escuta = new Escuta(rec);
                gramaticaAtual = null; falando = false; sair = false; Membros = new List<Membro>();
                CarregarConfig();
                Tick();
                Ligado = true;
                audio = new Thread(LacoAudio) { IsBackground = true, Name = "audio" };
                audio.Start();
                Registro.Escrever("Escuta ligada pelo hub.");
            }
            catch { Ligado = true; Desligar(); throw; }
        }

        public void Desligar()
        {
            if (!Ligado) return;
            sair = true; captura = null; Gravacao = null;
            bool parou = audio == null || audio.Join(3000);
            audio = null;
            if (rec != null && parou) rec.Dispose(); // se o áudio não parou, não dá para soltar o modelo em uso
            rec = null; escuta = null;
            if (voz != null) { try { voz.SpeakAsyncCancelAll(); } catch { } voz.Dispose(); voz = null; }
            if (unico != null) { try { unico.ReleaseMutex(); } catch { } unico.Dispose(); unico = null; }
            Ligado = false; Nivel = 0; EstadoEscuta = "Desligada"; Membros = new List<Membro>(); Voc = new Vocabulario();
            Registro.Escrever("Escuta desligada.");
        }

        public void CarregarConfig()
        {
            Cfg = Config.Carregar(ArqConfig);
            Srv = new Servidor(Cfg.PastaTroca);
            if (voz != null)
            {
                try { voz.SelectVoice("Microsoft Maria Desktop"); } catch { }
                voz.Volume = Cfg.VolumeVoz;
                voz.Rate = Cfg.VelocidadeVoz;
            }
            reiniciarMic = true;
            if (rec != null) Reconstruir();
            Registro.Escrever("Configuração carregada. Pasta de troca: " + Cfg.PastaTroca);
        }

        void Reconstruir()
        {
            Voc = Nomes.Montar(Membros, Cfg, rec.TemPalavra);
            Motor.Atualizar(Voc, Cfg);
            if (Voc.Gramatica != gramaticaAtual)
            {
                gramaticaAtual = Voc.Gramatica;
                gramaticaPedida = DateTime.Now;
                Interlocked.Exchange(ref gramaticaNova, Voc.Gramatica);
            }
            foreach (var a in Voc.Avisos) Registro.Escrever("Aviso: " + a);
        }

        /// O hub chama 4 vezes por segundo enquanto a escuta está ligada.
        public void Tick()
        {
            if (rec == null) return;
            var lista = Srv.LerMembrosSeMudou();
            if (lista != null)
            {
                string antes = string.Join("|", Membros.Select(m => m.RefId + m.Nome));
                string depois = string.Join("|", lista.Select(m => m.RefId + m.Nome));
                Membros = lista;
                if (antes != depois)
                {
                    Registro.Escrever("Lobby: " + lista.Count + " piloto(s): " + string.Join(", ", lista.Select(m => m.Nome)));
                    Reconstruir();
                }
            }
            Motor.Tick(DateTime.Now);
            // A tela foi fechada no meio da gravação: volta a ouvir.
            if (Gravacao != null && (DateTime.Now - Gravacao.UltimaVisita).TotalSeconds > 8) CancelarGravacao();
        }

        public void Falar(string texto)
        {
            Registro.Escrever("Voz: " + texto);
            if (voz == null) return;
            falando = true;
            voz.SpeakAsyncCancelAll();
            falaAtual = voz.SpeakAsync(texto);
        }

        public void TrocarMicrofone(string parte)
        {
            Config.SalvarMicrofone(ArqConfig, parte);
            Cfg.Microfone = parte;
            reiniciarMic = true;
        }

        /// O que aconteceria com a frase, sem falar em voz alta nem expulsar.
        public string Simular(string frase)
        {
            string f = Nomes.Minusculo((frase ?? "").Trim()).Replace(",", "").Replace("?", "").Replace(".", "");
            if (f.Length == 0) throw new Aviso("Escreva a frase que quer testar.");
            var linhas = new List<string>();
            var falar = Motor.Falar; var log = Motor.Log;
            Motor.Falar = s => linhas.Add(s);
            Motor.Log = s => { linhas.Add(s); log(s); };
            try { log("Simulação: \"" + f + "\""); Motor.Simular(f, DateTime.Now); }
            finally { Motor.Falar = falar; Motor.Log = log; }
            return linhas.Count > 0 ? linhas[linhas.Count - 1] : "A frase não tem o comando. Diga \"Claude, expulsar\" e o nome.";
        }

        public void Gravar(string nick)
        {
            if (!Ligado) throw new Aviso("Comece a ouvir antes de gravar a sua voz.");
            if (!Membros.Any(m => m.Nome == nick)) throw new Aviso("Este piloto saiu do lobby.");
            var g = new Gravando { Nick = nick };
            var sep = new Separador();
            sep.Pronta = som => sync.BeginInvoke((Action)(() => Recebida(g, som)));
            sep.Problema = msg => sync.BeginInvoke((Action)(() => { if (Gravacao == g && !g.Pronto) { g.Mensagem = msg; g.Erro = true; } }));
            Gravacao = g;
            captura = sep.Alimentar;
        }

        void Recebida(Gravando g, short[] som)
        {
            if (Gravacao != g || g.Pronto) return;
            g.Falas.Add(som); g.Erro = false;
            if (g.Falas.Count < Vozes.Vezes) { g.Mensagem = "Agora de novo."; return; }
            captura = null; g.Pronto = true;
            try
            {
                Vozes.Salvar(g.Nick, g.Falas);
                Registro.Escrever("Voz gravada para " + g.Nick + " (" + g.Falas.Count + " vezes).");
                g.Mensagem = "Gravado. Se o nome não sair de primeira na corrida, faça uma pausa antes dele.";
            }
            catch (Exception e) { g.Mensagem = "Não deu para salvar: " + e.Message; g.Erro = true; }
        }

        public void CancelarGravacao() { captura = null; Gravacao = null; }

        void LacoAudio()
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            while (!sair)
            {
                Microfone mic = null;
                try
                {
                    reiniciarMic = false;
                    string nome;
                    IntPtr dev = Microfone.Achar(Cfg.Microfone, out nome);
                    mic = new Microfone(dev, nome);
                    EstadoEscuta = "Ouvindo";
                    Registro.Escrever("Microfone aberto: " + nome);
                    bool estavaMudo = false, semSom = false;
                    DateTime ultimoSom = DateTime.Now;
                    mic.Ler((buf, n) =>
                    {
                        Nivel = Pico(buf, n);
                        // Zero absoluto só acontece com o microfone mudo (no headset ou no Windows).
                        if (Nivel > 0.0001f)
                        {
                            ultimoSom = DateTime.Now;
                            if (semSom) { semSom = false; EstadoEscuta = "Ouvindo"; Registro.Escrever("O som do microfone voltou."); }
                        }
                        else if (!semSom && (DateTime.Now - ultimoSom).TotalSeconds > 2)
                        {
                            semSom = true; EstadoEscuta = "Microfone mudo";
                            Registro.Escrever("Microfone mudo: chega só silêncio total (mudo no headset ou no Windows).");
                        }
                        // Troca a lista de nomes entre uma frase e outra (no máximo 4 s de espera).
                        if (gramaticaNova != null && (!escuta.NoMeioDaFrase || (DateTime.Now - gramaticaPedida).TotalSeconds > 4))
                            escuta.DefinirGramatica(Interlocked.Exchange(ref gramaticaNova, null));
                        var cap = captura;
                        if (cap != null) { cap(buf, n); estavaMudo = true; return; }
                        bool mudo = falando || DateTime.Now.Ticks < Interlocked.Read(ref mudoAte);
                        if (mudo) { estavaMudo = true; return; }
                        if (estavaMudo) { escuta.Reiniciar(); estavaMudo = false; }
                        var ouvido = escuta.Alimentar(buf, n);
                        if (ouvido != null) sync.BeginInvoke((Action)(() => { if (Ligado) Motor.Resultado(ouvido, DateTime.Now); }));
                    }, () => sair || reiniciarMic);
                }
                catch (Exception e)
                {
                    if (sair) return;
                    EstadoEscuta = "Sem microfone";
                    Registro.Escrever("Microfone: " + e.Message + " (tentando de novo em 1 s)");
                    for (int i = 0; i < 10 && !sair && !reiniciarMic; i++) Thread.Sleep(100);
                }
                finally { if (mic != null) mic.Dispose(); }
            }
        }

        static float Pico(byte[] b, int n)
        {
            int max = 0;
            for (int i = 0; i + 1 < n; i += 2)
            {
                int s = Math.Abs((int)(short)(b[i] | (b[i + 1] << 8)));
                if (s > max) max = s;
            }
            return max / 32768f;
        }
    }
}
