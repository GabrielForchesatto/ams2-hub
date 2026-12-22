using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace AMS2VozExpulsar
{
    /// Características do som (MFCC) e distância entre duas falas (DTW).
    static class Acustica
    {
        public const int Taxa = 16000, Janela = 400, Passo = 160, Nfft = 512, Filtros = 26, Coefs = 12;
        static readonly double[] Hamming = Enumerable.Range(0, Janela).Select(i => 0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (Janela - 1))).ToArray();
        static readonly double[][] Banco = CriarBanco();

        static double Mel(double f) { return 2595 * Math.Log10(1 + f / 700); }
        static double Hz(double m) { return 700 * (Math.Pow(10, m / 2595) - 1); }

        static double[][] CriarBanco()
        {
            double lo = Mel(80), hi = Mel(7600);
            var pts = Enumerable.Range(0, Filtros + 2).Select(i => Hz(lo + (hi - lo) * i / (Filtros + 1)) * Nfft / Taxa).ToArray();
            var b = new double[Filtros][];
            for (int f = 0; f < Filtros; f++)
            {
                b[f] = new double[Nfft / 2 + 1];
                for (int k = 0; k <= Nfft / 2; k++)
                {
                    double w = 0;
                    if (k >= pts[f] && k <= pts[f + 1]) w = (k - pts[f]) / (pts[f + 1] - pts[f]);
                    else if (k > pts[f + 1] && k <= pts[f + 2]) w = (pts[f + 2] - k) / (pts[f + 2] - pts[f + 1]);
                    b[f][k] = w;
                }
            }
            return b;
        }

        static void Fft(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { double t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double cr = 1, ci = 0;
                    for (int k = 0; k < len / 2; k++)
                    {
                        int a = i + k, b = i + k + len / 2;
                        double xr = re[b] * cr - im[b] * ci, xi = re[b] * ci + im[b] * cr;
                        re[b] = re[a] - xr; im[b] = im[a] - xi; re[a] += xr; im[a] += xi;
                        double t = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = t;
                    }
                }
            }
        }

        /// Energia (log) de cada quadro de 10 ms.
        public static double[] Energia(short[] s)
        {
            int n = Math.Max(0, (s.Length - Janela) / Passo + 1);
            var e = new double[n];
            for (int q = 0; q < n; q++)
            {
                double soma = 1e-3;
                for (int i = 0; i < Janela; i++) { double v = s[q * Passo + i]; soma += v * v; }
                e[q] = 10 * Math.Log10(soma / Janela);
            }
            return e;
        }

        /// Corta o silêncio do começo e do fim. Devolve null se não há fala.
        public static short[] CortarSilencio(short[] s)
        {
            var e = Energia(s);
            if (e.Length < 10) return null;
            var ord = e.OrderBy(x => x).ToArray();
            double piso = ord[ord.Length / 10], pico = ord[ord.Length - 1 - ord.Length / 50];
            if (pico - piso < 12) return null; // nada acima do ruído
            double lim = Math.Max(piso + (pico - piso) * 0.35, pico - 40);
            int ini = Array.FindIndex(e, x => x > lim), fim = Array.FindLastIndex(e, x => x > lim);
            if (ini < 0 || fim - ini < 12) return null; // menos de ~0,15 s
            ini = Math.Max(0, ini - 4); fim = Math.Min(e.Length - 1, fim + 4);
            int a = ini * Passo, b = Math.Min(s.Length, fim * Passo + Janela);
            var r = new short[b - a];
            Array.Copy(s, a, r, 0, r.Length);
            return r;
        }

        /// Energia de cada faixa de frequência (escala mel, linear) por quadro de 10 ms.
        public static double[][] Mel(short[] s)
        {
            int n = Math.Max(0, (s.Length - Janela) / Passo + 1);
            var r = new double[n][];
            var re = new double[Nfft]; var im = new double[Nfft];
            for (int q = 0; q < n; q++)
            {
                Array.Clear(re, 0, Nfft); Array.Clear(im, 0, Nfft);
                double ant = q * Passo > 0 ? s[q * Passo - 1] : 0;
                for (int i = 0; i < Janela; i++) { double v = s[q * Passo + i]; re[i] = (v - 0.97 * ant) * Hamming[i]; ant = v; }
                Fft(re, im);
                r[q] = new double[Filtros];
                for (int f = 0; f < Filtros; f++)
                {
                    double soma = 0;
                    var w = Banco[f];
                    for (int k = 0; k <= Nfft / 2; k++) if (w[k] > 0) soma += w[k] * (re[k] * re[k] + im[k] * im[k]);
                    r[q][f] = soma;
                }
            }
            return r;
        }

        /// Ruído de fundo de cada faixa: os 10% de quadros mais baixos.
        public static double[] Piso(double[][] mel)
        {
            var p = new double[Filtros];
            if (mel.Length == 0) return p;
            for (int f = 0; f < Filtros; f++)
            {
                var v = mel.Select(x => x[f]).OrderBy(x => x).ToArray();
                p[f] = v[v.Length / 10];
            }
            return p;
        }

        /// MFCC (c1..c12) com média tirada, mais as variações (delta): 24 números por quadro.
        /// Com piso: o que estiver abaixo do ruído vira ruído, igual nas duas falas comparadas.
        public static double[][] Caracteristicas(double[][] mel, double[] piso)
        {
            int n = mel.Length;
            var c = new double[n][];
            var lg = new double[Filtros];
            for (int q = 0; q < n; q++)
            {
                for (int f = 0; f < Filtros; f++) lg[f] = Math.Log(Math.Max(mel[q][f], piso == null ? 0 : piso[f]) + 1e-6);
                c[q] = new double[Coefs];
                for (int k = 1; k <= Coefs; k++)
                {
                    double soma = 0;
                    for (int f = 0; f < Filtros; f++) soma += lg[f] * Cos[k, f];
                    c[q][k - 1] = soma;
                }
            }
            if (n == 0) return c;
            for (int k = 0; k < Coefs; k++)
            {
                double m = 0;
                for (int q = 0; q < n; q++) m += c[q][k];
                m /= n;
                for (int q = 0; q < n; q++) c[q][k] -= m;
            }
            var r = new double[n][];
            for (int q = 0; q < n; q++)
            {
                r[q] = new double[Coefs * 2];
                Array.Copy(c[q], r[q], Coefs);
                var a = c[Math.Max(0, q - 2)]; var b = c[Math.Max(0, q - 1)]; var d = c[Math.Min(n - 1, q + 1)]; var e = c[Math.Min(n - 1, q + 2)];
                for (int k = 0; k < Coefs; k++) r[q][Coefs + k] = ((d[k] - b[k]) + 2 * (e[k] - a[k])) / 10;
            }
            return r;
        }

        static readonly double[,] Cos = CriarCos();
        static double[,] CriarCos()
        {
            var t = new double[Coefs + 1, Filtros];
            for (int k = 1; k <= Coefs; k++) for (int f = 0; f < Filtros; f++) t[k, f] = Math.Cos(Math.PI * k * (f + 0.5) / Filtros);
            return t;
        }

        public static double[] Soma(double[] a, double[] b) { return a.Select((x, i) => x + b[i]).ToArray(); }
        /// Distância entre duas falas, já dividida pelo tamanho (comparável entre nomes curtos e longos).
        public static double Distancia(double[][] a, double[][] b)
        {
            int n = a.Length, m = b.Length;
            if (n == 0 || m == 0) return double.MaxValue;
            if (Math.Max(n, m) > 2.5 * Math.Min(n, m)) return double.MaxValue;
            int faixa = Math.Max(Math.Abs(n - m) + 5, Math.Max(n, m) / 3);
            var D = new double[n + 1, m + 1];
            for (int i = 0; i <= n; i++) for (int j = 0; j <= m; j++) D[i, j] = double.MaxValue;
            D[0, 0] = 0;
            for (int i = 1; i <= n; i++)
            {
                int c = (int)Math.Round((double)i * m / n);
                for (int j = Math.Max(1, c - faixa); j <= Math.Min(m, c + faixa); j++)
                {
                    double d = 0;
                    var x = a[i - 1]; var y = b[j - 1];
                    for (int k = 0; k < x.Length; k++) { double t = x[k] - y[k]; d += t * t; }
                    d = Math.Sqrt(d);
                    double best = Math.Min(D[i - 1, j - 1] == double.MaxValue ? double.MaxValue : D[i - 1, j - 1] + d,
                                  Math.Min(D[i - 1, j] == double.MaxValue ? double.MaxValue : D[i - 1, j] + d,
                                           D[i, j - 1] == double.MaxValue ? double.MaxValue : D[i, j - 1] + d));
                    D[i, j] = best;
                }
            }
            return D[n, m] == double.MaxValue ? double.MaxValue : D[n, m] / (n + m);
        }
    }

    /// Uma fala pronta para comparar: energia por faixa (só a parte com voz) e o ruído de fundo dela.
    sealed class Fala
    {
        public double[][] Mel;
        public double[] Piso;

        /// null se não há voz no som.
        public static Fala De(short[] som)
        {
            var s = Acustica.CortarSilencio(som);
            if (s == null) return null;
            return new Fala { Mel = Acustica.Mel(s), Piso = Acustica.Piso(Acustica.Mel(som)) };
        }

        public Fala Pular(int quadros) { return quadros == 0 ? this : new Fala { Mel = Mel.Skip(quadros).ToArray(), Piso = Piso }; }

        /// Distância entre duas falas, cada uma com o ruído da outra somado ao seu.
        public static double Distancia(Fala a, Fala b)
        {
            if (Math.Max(a.Mel.Length, b.Mel.Length) > 2.5 * Math.Min(a.Mel.Length, b.Mel.Length)) return double.MaxValue;
            var p = Acustica.Soma(a.Piso, b.Piso);
            return Acustica.Distancia(Acustica.Caracteristicas(a.Mel, p), Acustica.Caracteristicas(b.Mel, p));
        }
    }

    /// As gravações de um nick, feitas pelo painel.
    sealed class VozGravada
    {
        public string Nick, Pasta;
        public List<Fala> Modelos = new List<Fala>();
        /// Distância média entre as gravações dele mesmo: régua do que é "parecido".
        public double Referencia;
    }

    /// Guarda e compara as gravações (pasta "vozes", uma subpasta por nick).
    sealed class Vozes
    {
        public const int Vezes = 3;
        /// Distância aceita = diferença normal entre as próprias gravações × Folga, entre LimiteMin e LimiteMax.
        public static double Folga = 2.5, LimiteMin = 7, LimiteMax = 11;
        /// E a fala tem de ficar claramente mais perto do escolhido que do segundo colocado.
        public static double Vantagem = 0.75;

        readonly string raiz;
        Dictionary<string, VozGravada> porNick = new Dictionary<string, VozGravada>();

        public Vozes(string pasta) { raiz = pasta; Carregar(); }

        public bool Tem(string nick) { return porNick.ContainsKey(nick); }
        public int Total { get { return porNick.Count; } }

        static string NomePasta(string nick)
        {
            var limpo = new string(nick.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
            if (limpo.Length > 30) limpo = limpo.Substring(0, 30);
            using (var md5 = MD5.Create())
            {
                var h = md5.ComputeHash(Encoding.UTF8.GetBytes(nick));
                return limpo + "_" + BitConverter.ToString(h, 0, 4).Replace("-", "").ToLowerInvariant();
            }
        }

        public void Carregar()
        {
            var novo = new Dictionary<string, VozGravada>();
            if (Directory.Exists(raiz))
                foreach (string d in Directory.GetDirectories(raiz))
                {
                    try
                    {
                        string arq = Path.Combine(d, "nick.txt");
                        if (!File.Exists(arq)) continue;
                        var v = new VozGravada { Nick = File.ReadAllText(arq, Encoding.UTF8).Trim(), Pasta = d };
                        for (int i = 1; i <= Vezes; i++)
                        {
                            string w = Path.Combine(d, i + ".wav");
                            if (!File.Exists(w)) continue;
                            var f = Fala.De(Wav.Ler(w));
                            if (f != null) v.Modelos.Add(f);
                        }
                        if (v.Modelos.Count < 2 || v.Nick.Length == 0) continue;
                        v.Referencia = CalcularReferencia(v.Modelos);
                        novo[v.Nick] = v;
                    }
                    catch (Exception e) { Registro.Escrever("Gravação em " + d + " com problema: " + e.Message); }
                }
            porNick = novo;
        }

        static double CalcularReferencia(List<Fala> m)
        {
            var d = new List<double>();
            for (int i = 0; i < m.Count; i++)
                for (int j = i + 1; j < m.Count; j++)
                {
                    double x = Fala.Distancia(m[i], m[j]);
                    if (x != double.MaxValue) d.Add(x);
                }
            return d.Count == 0 ? 0 : d.Average();
        }

        /// Salva as gravações (som com um pouco de silêncio em volta) de um nick, trocando as antigas.
        public void Salvar(string nick, List<short[]> falas)
        {
            string d = Path.Combine(raiz, NomePasta(nick));
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "nick.txt"), nick, Encoding.UTF8);
            for (int i = 0; i < falas.Count; i++) Wav.Gravar(Path.Combine(d, (i + 1) + ".wav"), falas[i]);
            Carregar();
        }

        public void Apagar(string nick)
        {
            VozGravada v;
            if (porNick.TryGetValue(nick, out v)) { try { Directory.Delete(v.Pasta, true); } catch { } }
            Carregar();
        }

        /// Distância da fala até as gravações do nick (média das 2 mais próximas).
        static double Pontos(VozGravada v, Fala f)
        {
            // O trecho pode trazer o fim de "expulsar" grudado no nome: testa começos até 0,4 s adiante.
            double melhor = double.MaxValue;
            for (int ini = 0; ini <= 40 && f.Mel.Length - ini >= 15; ini += 8)
            {
                var g = f.Pular(ini);
                var d = v.Modelos.Select(x => Fala.Distancia(g, x)).OrderBy(x => x).ToList();
                if (d[0] == double.MaxValue) continue;
                double p = d.Count >= 2 && d[1] != double.MaxValue ? (d[0] + d[1]) / 2 : d[0];
                if (p < melhor) melhor = p;
            }
            return melhor;
        }

        static double Limite(VozGravada v) { return Math.Max(LimiteMin, Math.Min(LimiteMax, v.Referencia * Folga)); }

        /// Qual dos candidatos (nicks no lobby com gravação) a fala parece. null se nenhum com segurança.
        public string Comparar(short[] som, IEnumerable<string> candidatos, out string detalhe)
        {
            detalhe = "";
            var f = Fala.De(som);
            if (f == null) { detalhe = "sem fala no trecho"; return null; }
            var lista = candidatos.Where(porNick.ContainsKey).Distinct()
                .Select(n => new { Nick = n, V = porNick[n], P = Pontos(porNick[n], f) })
                .Where(x => x.P != double.MaxValue).OrderBy(x => x.P).ToList();
            if (lista.Count == 0) { detalhe = "nenhuma gravação compatível (" + (f.Mel.Length * 10) + " ms)"; return null; }
            detalhe = string.Join(", ", lista.Take(3).Select(x => x.Nick + " " + x.P.ToString("0.0") + "/" + Limite(x.V).ToString("0.0")));
            var b = lista[0];
            if (b.P > Limite(b.V)) return null;
            if (lista.Count > 1 && b.P > lista[1].P * Vantagem) return null;
            return b.Nick;
        }

        /// A fala é bem parecida com a gravação deste nick? (para não confundir com outro nome reconhecido)
        public bool Parecida(short[] som, string nick)
        {
            VozGravada v;
            if (!porNick.TryGetValue(nick, out v)) return false;
            var f = Fala.De(som);
            return f != null && Pontos(v, f) <= Limite(v) * 0.8;
        }
    }
    static class Wav
    {
        public static short[] Ler(string arq)
        {
            byte[] b = File.ReadAllBytes(arq);
            int i = 12;
            while (i + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, i, 4);
                int tam = BitConverter.ToInt32(b, i + 4);
                if (id == "data")
                {
                    int n = Math.Min(tam, b.Length - i - 8) / 2;
                    var r = new short[n];
                    Buffer.BlockCopy(b, i + 8, r, 0, n * 2);
                    return r;
                }
                i += 8 + tam + (tam & 1);
            }
            return new short[0];
        }

        public static void Gravar(string arq, short[] s)
        {
            using (var w = new BinaryWriter(File.Create(arq)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + s.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(s.Length * 2);
                var b = new byte[s.Length * 2];
                Buffer.BlockCopy(s, 0, b, 0, b.Length);
                w.Write(b);
            }
        }
    }
}
