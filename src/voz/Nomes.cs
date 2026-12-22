using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace AMS2VozExpulsar
{
    /// Como cada piloto do lobby pode ser falado.
    sealed class Falavel
    {
        public Membro M;
        public List<string> Frases = new List<string>();
        public string Aviso = "";
        /// Pedaços do nick que o reconhecedor não conhece, antes e depois do que ele conhece.
        public bool FaltaAntes, FaltaDepois;
    }

    sealed class Vocabulario
    {
        public Dictionary<string, Membro> PorFrase = new Dictionary<string, Membro>();
        public List<Falavel> Pilotos = new List<Falavel>();
        public List<string> Ativacao = new List<string>(), Verbos = new List<string>();
        public List<string> Avisos = new List<string>();
        public string Gramatica = "[]";
    }

    static class Nomes
    {
        static readonly CultureInfo Br = new CultureInfo("pt-BR");
        public static string Minusculo(string s) { return (s ?? "").ToLower(Br); }

        static readonly string[] Unidades = { "zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze", "catorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove" };
        static readonly string[] Dezenas = { "", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa" };

        static IEnumerable<string> PorExtenso(string digitos)
        {
            int n;
            if (digitos.Length > 2 || !int.TryParse(digitos, out n)) { foreach (char c in digitos) if (c >= '0' && c <= '9') yield return Unidades[c - '0']; yield break; }
            if (n < 20) { yield return Unidades[n]; yield break; }
            yield return Dezenas[n / 10];
            if (n % 10 != 0) { yield return "e"; yield return Unidades[n % 10]; }
        }

        /// Número no meio de letras costuma ser letra disfarçada: "Br4b0" -> "Brabo", "G0D" -> "GOD".
        static string SemDisfarce(string nome)
        {
            const string de = "01345 7", para = "oieas t";
            var c = (nome ?? "").ToCharArray();
            for (int i = 1; i < c.Length; i++)
            {
                int k = de.IndexOf(c[i]);
                if (k < 0 || c[i] == ' ' || !char.IsLetter(c[i - 1])) continue;
                bool letraDepois = i + 1 < c.Length && char.IsLetter(c[i + 1]);
                if (letraDepois) c[i] = char.IsUpper(c[i - 1]) && char.IsUpper(c[i + 1]) ? char.ToUpper(para[k]) : para[k];
            }
            return new string(c);
        }

        static List<string> Pedacos(string nome)
        {
            var sb = new StringBuilder();
            char ant = ' ';
            foreach (char c in SemDisfarce(nome))
            {
                bool quebra = (char.IsLower(ant) && char.IsUpper(c)) || (char.IsLetter(ant) && char.IsDigit(c)) || (char.IsDigit(ant) && char.IsLetter(c));
                if (quebra) sb.Append(' ');
                sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
                ant = c;
            }
            return Minusculo(sb.ToString()).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        /// "LoboAzul_BR77" -> lobo, azul, br, setenta, e, sete
        public static List<string> Tokens(string nome)
        {
            return Pedacos(nome).SelectMany(t => char.IsDigit(t[0]) ? PorExtenso(t) : new[] { t }).ToList();
        }

        static readonly Dictionary<char, string> Acentos = new Dictionary<char, string> {
            { 'a', "áãâà" }, { 'e', "éê" }, { 'i', "í" }, { 'o', "óõô" }, { 'u', "úü" }, { 'c', "ç" } };

        static string ComAcento(string w, Func<string, bool> tem)
        {
            if (tem(w)) return w;
            if (w.Length < 3) return null;
            for (int i = 0; i < w.Length; i++)
            {
                string alt;
                if (!Acentos.TryGetValue(w[i], out alt)) continue;
                foreach (char c in alt)
                {
                    string t = w.Substring(0, i) + c + w.Substring(i + 1);
                    if (tem(t)) return t;
                }
            }
            return null;
        }

        // Grafias que soam igual ou quase: "gatto" -> "gato", "valentin" -> "valentim".
        static readonly string[,] Grafias = {
            { "tt", "t" }, { "nn", "n" }, { "ll", "l" }, { "ff", "f" }, { "pp", "p" }, { "cc", "c" }, { "mm", "m" }, { "gg", "g" }, { "zz", "z" }, { "ii", "i" },
            { "ph", "f" }, { "th", "t" }, { "ck", "c" }, { "ke", "que" }, { "ki", "qui" }, { "k", "c" }, { "y", "i" }, { "w", "v" }, { "w", "u" }, { "z", "s" }, { "s", "z" } };

        static string ComGrafia(string w, Func<string, bool> tem)
        {
            string r = ComAcento(w, tem);
            if (r != null || w.Length < 4) return r;
            var vistas = new HashSet<string> { w };
            var nivel = new List<string> { w };
            for (int passo = 0; passo < 2; passo++)
            {
                var prox = new List<string>();
                foreach (string x in nivel)
                {
                    for (int g = 0; g < Grafias.GetLength(0); g++)
                        if (x.Contains(Grafias[g, 0])) prox.Add(x.Replace(Grafias[g, 0], Grafias[g, 1]));
                    if (x.EndsWith("n")) prox.Add(x.Substring(0, x.Length - 1) + "m");
                }
                nivel = prox.Where(vistas.Add).ToList();
                foreach (string x in nivel) { r = ComAcento(x, tem); if (r != null) return r; }
            }
            return null;
        }

        /// O que falar para uma palavra do nick, com palavras que o modelo conhece; null se não houver.
        static string Resolver(string w, Func<string, bool> tem)
        {
            string r = ComGrafia(w, tem);
            if (r != null || w.Length < 6) return r;
            // Duas palavras juntas: "tiagomar" -> "tiago mar". Prefere a divisão mais equilibrada.
            for (int d = 0; d <= w.Length / 2; d++)
                foreach (int corte in new[] { w.Length / 2 + d, w.Length / 2 - d })
                {
                    if (corte < 3 || w.Length - corte < 3) continue;
                    string a = ComAcento(w.Substring(0, corte), tem), b = a == null ? null : ComAcento(w.Substring(corte), tem);
                    if (b != null) return a + " " + b;
                }
            // Três palavras juntas: "gomesrochapiloto" -> "gomes rocha piloto".
            if (w.Length >= 10)
                for (int c1 = 3; c1 <= w.Length - 6; c1++)
                {
                    string a = ComAcento(w.Substring(0, c1), tem);
                    if (a == null) continue;
                    for (int c2 = c1 + 3; c2 <= w.Length - 3; c2++)
                    {
                        string b = ComAcento(w.Substring(c1, c2 - c1), tem), c = b == null ? null : ComAcento(w.Substring(c2), tem);
                        if (c != null) return a + " " + b + " " + c;
                    }
                }
            // Começo do nick: "heitorc" -> "heitor".
            for (int n = w.Length - 1; n >= 4 && n * 10 >= w.Length * 7; n--)
            {
                r = ComAcento(w.Substring(0, n), tem);
                if (r != null) return r;
            }
            return null;
        }

        static string SemAcento(string s)
        {
            return new string(s.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }

        /// Parecida demais com o nome de quem está no lobby ("érica" e "erik"): não serve de distração.
        static bool Parecidas(string a, string b)
        {
            a = SemAcento(a); b = SemAcento(b);
            if (a == b) return true;
            if (a[0] != b[0] || Math.Abs(a.Length - b.Length) > 2) return false;
            var d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (int j = 0; j <= b.Length; j++) d[0, j] = j;
            for (int i = 1; i <= a.Length; i++)
                for (int j = 1; j <= b.Length; j++)
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j], d[i, j - 1]) + 1, d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            return d[a.Length, b.Length] <= (a.Length >= 7 ? 2 : a.Length >= 4 && a.Substring(0, 3) == b.Substring(0, Math.Min(3, b.Length)) ? 2 : 1);
        }

        static bool Contem(string nome, string parte)
        {
            return parte.Length > 0 && Minusculo(nome).Contains(Minusculo(parte));
        }

        public static Vocabulario Montar(List<Membro> membros, Config cfg, Func<string, bool> temPalavra)
        {
            var v = new Vocabulario();
            Func<List<string>, string, List<string>> validas = (lista, oque) =>
            {
                var fora = lista.Where(w => !temPalavra(w)).ToList();
                if (fora.Count > 0) v.Avisos.Add(oque + " que o reconhecedor não conhece (ignoradas): " + string.Join(", ", fora));
                return lista.Where(temPalavra).ToList();
            };
            v.Ativacao = validas(cfg.Ativacao, "Palavras de ativação");
            v.Verbos = validas(cfg.Verbos, "Verbos");

            var candidatas = new Dictionary<string, HashSet<Membro>>();
            Action<string, Membro> add = (frase, m) =>
            {
                HashSet<Membro> s;
                if (!candidatas.TryGetValue(frase, out s)) candidatas[frase] = s = new HashSet<Membro>();
                s.Add(m);
            };

            var porMembro = new Dictionary<Membro, Falavel>();
            foreach (var m in membros)
            {
                var f = new Falavel { M = m };
                porMembro[m] = f;
                v.Pilotos.Add(f);
                if (cfg.Protegidos.Any(p => Contem(m.Nome, p))) { f.Aviso = "protegido"; continue; }

                var completo = new List<string>();
                var semNumeros = new List<string>();
                foreach (string t in Pedacos(m.Nome))
                {
                    if (char.IsDigit(t[0])) { completo.AddRange(PorExtenso(t).Where(temPalavra)); continue; }
                    string r = Resolver(t, temPalavra);
                    if (r == null)
                    {
                        if (t.Length >= 3) { if (semNumeros.Count == 0) f.FaltaAntes = true; else f.FaltaDepois = true; }
                        continue;
                    }
                    completo.AddRange(r.Split(' '));
                    if (t.Length > 1) semNumeros.AddRange(r.Split(' '));
                }
                // Sem confirmação, um nick que só sobrou em letras soltas ou números não vale como nome.
                if (!semNumeros.Any(x => x.Length >= 3)) continue;
                add(string.Join(" ", completo), m);
                add(string.Join(" ", semNumeros), m);
                if (semNumeros[0].Length >= 4) add(semNumeros[0], m);
            }

            foreach (var ap in cfg.Apelidos)
            {
                var alvo = membros.Where(m => Contem(m.Nome, ap.Value) && !cfg.Protegidos.Any(p => Contem(m.Nome, p))).ToList();
                if (alvo.Count != 1) continue; // apelido de quem não está no lobby (normal) ou ambíguo
                var brutas = Tokens(ap.Key);
                var fora = brutas.Where(w => ComAcento(w, temPalavra) == null).ToList();
                if (brutas.Count == 0 || fora.Count > 0) { v.Avisos.Add("Apelido \"" + ap.Key + "\" tem palavras que o reconhecedor não conhece: " + string.Join(", ", fora)); continue; }
                add(string.Join(" ", brutas.Select(w => ComAcento(w, temPalavra))), alvo[0]);
            }

            foreach (var kv in candidatas.Where(kv => kv.Value.Count == 1))
            {
                var m = kv.Value.First();
                v.PorFrase[kv.Key] = m;
                porMembro[m].Frases.Add(kv.Key);
            }
            foreach (var f in v.Pilotos.Where(f => f.Frases.Count == 0 && f.Aviso.Length == 0))
                f.Aviso = candidatas.Any(kv => kv.Value.Contains(f.M)) ? "igual a outro piloto: use apelido" : "precisa de apelido";

            var g = new List<string>();
            foreach (string w in v.Ativacao)
                foreach (string vb in v.Verbos)
                {
                    foreach (string frase in v.PorFrase.Keys) g.Add(w + " " + vb + " " + frase);
                    g.Add(w + " " + vb + " [unk]");
                }
            g.AddRange(v.PorFrase.Keys); // o nome sozinho, depois de uma pausa
            var usadas = new HashSet<string>(v.PorFrase.Keys.SelectMany(k => k.Split(' ')));
            if (v.Ativacao.Count > 0 && v.Verbos.Count > 0)
                foreach (string d in Distracoes.Palavras.Distinct().Where(d => !usadas.Any(x => Parecidas(x, d)) && temPalavra(d)))
                    g.Add(v.Ativacao[0] + " " + v.Verbos[0] + " " + d);
            g.Add("[unk]");
            v.Gramatica = new JavaScriptSerializer().Serialize(g);
            return v;
        }
    }
}
