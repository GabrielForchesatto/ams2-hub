using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Web.Script.Serialization;

namespace AMS2VozExpulsar
{
    sealed class Palavra
    {
        public string T;
        public double Conf = 1, Ini, Fim;
    }

    /// Regras do comando: "claude expulsar <nome>" -> pedido ao servidor na hora -> resposta falada.
    sealed class Motor
    {
        public Action<string> Falar = s => { };
        public Action<string> Log = s => { };
        public Func<bool> ServidorAtivo = () => true;
        public Func<Membro, string> PedirExpulsao = m => null;
        public Func<string, Resposta> LerResposta = id => null;
        public Action DescartarPedido = () => { };

        /// Depois de "claude, expulsar" e uma pausa, quanto tempo o nome ainda vale sozinho.
        const double EsperaNome = 4;
        /// Barulho logo depois do nome, com menos que isto de pausa, conta como parte do nome.
        const double PausaDepoisDoNome = 0.3;

        Vocabulario voc = new Vocabulario();
        Config cfg = new Config();

        DateTime esperaNomeAte = DateTime.MinValue;
        readonly Queue<Membro> fila = new Queue<Membro>();
        string pedidoId;
        Membro pedidoMembro;
        DateTime pedidoPrazo;

        public string UltimaFrase = "";
        public string Situacao
        {
            get
            {
                if (pedidoId != null) return "Expulsando " + pedidoMembro.Nome + "...";
                return DateTime.Now < esperaNomeAte ? "Esperando o nome do piloto" : "Ouvindo";
            }
        }

        public void Atualizar(Vocabulario v, Config c) { voc = v; cfg = c; }

        public static string NomeFalado(Membro m)
        {
            var t = Nomes.Tokens(m.Nome);
            return t.Count > 0 ? string.Join(" ", t) : m.Nome;
        }

        /// Gravações da voz do organizador para nicks que o reconhecedor não conhece.
        public Vozes Vozes;
        long fimAnterior = -1;

        public void Resultado(Ouvido o, DateTime agora)
        {
            var p = Interpretar(o.Json);
            long antes = fimAnterior;
            fimAnterior = o.Fim;
            if (p.All(x => x.T == "[unk]"))
            {
                // Depois de "claude, expulsar" e uma pausa: um nome que o reconhecedor não conhece vem vazio.
                if (agora < esperaNomeAte && TemFala(o.Trecho(antes, o.Fim)))
                {
                    esperaNomeAte = DateTime.MinValue;
                    UltimaFrase = "(nome fora do vocabulário)";
                    if (!PorVoz(o.Trecho(antes, o.Fim), agora, false)) Falar("Não reconheci o piloto.");
                }
                return;
            }
            Frase(p, agora, false, o, antes);
        }

        /// Botão "Simular" do painel: mostra o que aconteceria, sem expulsar ninguém.
        public void Simular(string texto, DateTime agora)
        {
            var p = texto.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Select(t => new Palavra { T = t }).ToList();
            if (p.Count > 0 && !p.All(x => x.T == "[unk]")) Frase(p, agora, true, null, -1);
        }

        static bool TemFala(short[] s) { return s.Length > 0 && Acustica.CortarSilencio(s) != null; }

        IEnumerable<Membro> ComGravacao()
        {
            if (Vozes == null) return Enumerable.Empty<Membro>();
            return voc.Pilotos.Where(f => f.Aviso != "protegido" && Vozes.Tem(f.M.Nome)).Select(f => f.M);
        }

        /// Compara o trecho com as gravações de quem está no lobby. true se achou e agiu.
        bool PorVoz(short[] trecho, DateTime agora, bool simulacao)
        {
            var cands = ComGravacao().ToList();
            if (cands.Count == 0 || trecho == null) return false;
            string detalhe;
            string nick = Vozes.Comparar(trecho, cands.Select(c => c.Nome), out detalhe);
            Log("Comparação com as gravações: " + (nick ?? "nenhuma com segurança") + " (" + detalhe + ")");
            if (nick == null) return false;
            Agir(cands.First(c => c.Nome == nick), agora, simulacao);
            return true;
        }

        void Frase(List<Palavra> p, DateTime agora, bool simulacao, Ouvido o, long antes)
        {
            UltimaFrase = string.Join(" ", p.Select(x => x.T)) + "  (" + Num(p.Min(x => x.Conf)) + ")";

            int i = -1;
            for (int k = 0; k + 1 < p.Count; k++)
                if (voc.Ativacao.Contains(p[k].T) && voc.Verbos.Contains(p[k + 1].T)) i = k;

            List<Palavra> nome;
            long iniNome = antes;
            if (i >= 0)
            {
                if (p[i].Conf < 0.5 || p[i + 1].Conf < 0.5) { Log("Ouvi com pouca certeza, ignorado: " + Detalhe(p)); return; }
                nome = p.Skip(i + 2).ToList();
                if (o != null) iniNome = o.Posicao(p[i + 1].Fim);
                if (nome.All(x => x.T == "[unk]"))
                {
                    // Nome fora do vocabulário: o reconhecedor não devolve palavra, mas o som está lá.
                    var t = o == null ? null : o.Trecho(iniNome, o.Fim);
                    if (t != null && TemFala(t))
                    {
                        esperaNomeAte = DateTime.MinValue;
                        Log("Ouvi: " + Detalhe(p) + " + nome fora do vocabulário");
                        if (!PorVoz(t, agora, simulacao)) Falar("Não reconheci o piloto.");
                        return;
                    }
                    esperaNomeAte = agora.AddSeconds(EsperaNome);
                    Log("Ouvi \"" + UltimaFrase + "\"; esperando o nome.");
                    return;
                }
            }
            else if (agora < esperaNomeAte) nome = p;
            else { Log("Ouvi (sem comando): " + UltimaFrase); return; }

            esperaNomeAte = DateTime.MinValue;
            Log("Ouvi: " + Detalhe(p));
            var trecho = o == null ? null : o.Trecho(iniNome, o.Fim);

            // Barulho depois de uma pausa não faz parte do nome.
            for (int k = 1; k < nome.Count; k++)
                if (nome[k].T == "[unk]" && nome[k].Ini - nome[k - 1].Fim >= PausaDepoisDoNome) { nome = nome.Take(k).ToList(); break; }

            Membro m;
            string frase = string.Join(" ", nome.Select(x => x.T));
            if (!voc.PorFrase.TryGetValue(frase, out m) && !Parcial(ref nome, out m))
            {
                if (!PorVoz(trecho, agora, simulacao)) Falar("Não reconheci o piloto.");
                return;
            }
            if (nome.Min(x => x.Conf) < cfg.ConfiancaMinima)
            {
                if (!PorVoz(trecho, agora, simulacao)) Falar("Não entendi o nome. Repita.");
                return;
            }
            // O reconhecedor achou um nome, mas a fala é igual à gravação de outro piloto: na dúvida, ninguém sai.
            if (trecho != null && Vozes != null)
            {
                var outro = ComGravacao().FirstOrDefault(c => c.RefId != m.RefId && Vozes.Parecida(trecho, c.Nome));
                if (outro != null)
                {
                    Log("Ouvi " + m.Nome + ", mas a fala parece a gravação de " + outro.Nome + "; ninguém expulso.");
                    Falar("Não reconheci o piloto.");
                    return;
                }
            }
            Agir(m, agora, simulacao);
        }

        void Agir(Membro m, DateTime agora, bool simulacao)
        {
            if (simulacao) { Log("Simulação: expulsaria " + m.Nome + ". Nada foi enviado."); return; }
            if (pedidoId != null)
            {
                if (pedidoMembro.RefId != m.RefId && !fila.Any(x => x.RefId == m.RefId)) fila.Enqueue(m);
                return;
            }
            Executar(m, agora);
        }

        /// Nick com um pedaço que o reconhecedor não conhece ("Vicky Medeiros"): aceita até 2 palavras
        /// estranhas no lugar desse pedaço, desde que não sejam o nome de outro piloto.
        bool Parcial(ref List<Palavra> nome, out Membro m)
        {
            m = null;
            List<Palavra> melhor = null;
            foreach (var f in voc.Pilotos.Where(x => x.FaltaAntes || x.FaltaDepois))
                foreach (string frase in f.Frases)
                {
                    int n = frase.Split(' ').Length, sobra = nome.Count - n;
                    if (sobra < 1 || sobra > 2 || frase.Length < 5) continue;
                    foreach (bool antes in new[] { true, false })
                    {
                        if (antes ? !f.FaltaAntes : !f.FaltaDepois) continue;
                        var certas = (antes ? nome.Skip(sobra) : nome.Take(n)).ToList();
                        var estranhas = antes ? nome.Take(sobra) : nome.Skip(n);
                        if (string.Join(" ", certas.Select(x => x.T)) != frase) continue;
                        if (estranhas.Any(x => x.Conf >= 0.9 && voc.PorFrase.ContainsKey(x.T))) continue;
                        if (m != null && m.RefId != f.M.RefId) { m = null; return false; }
                        m = f.M; melhor = certas;
                    }
                }
            if (m != null) nome = melhor;
            return m != null;
        }

        void Executar(Membro m, DateTime agora)
        {
            if (!ServidorAtivo())
            {
                Log("Servidor sem sinal do addon; expulsão de " + m.Nome + " não enviada.");
                Falar("O servidor não está respondendo. Nada foi feito.");
                return;
            }
            string id = null;
            try { id = PedirExpulsao(m); } catch (Exception e) { Log("Erro ao gravar o pedido: " + e.Message); }
            if (id == null) { Falar("Não consegui falar com o servidor. Nada foi feito."); return; }
            Log("Pedido de expulsão enviado: " + m.Nome + " (id " + id + ")");
            pedidoId = id; pedidoMembro = m; pedidoPrazo = agora.AddSeconds(4);
        }

        public void Tick(DateTime agora)
        {
            if (esperaNomeAte != DateTime.MinValue && agora >= esperaNomeAte)
            {
                esperaNomeAte = DateTime.MinValue;
                Falar("Não entendi o nome.");
            }
            if (pedidoId == null) return;
            var r = LerResposta(pedidoId);
            if (r != null)
            {
                string n = NomeFalado(pedidoMembro);
                Log("Resposta do servidor: " + r.Status + " (" + pedidoMembro.Nome + ")");
                if (r.Status == "ok") Falar(n + " expulso.");
                else if (r.Status == "nao_encontrado") Falar(n + " já não está no servidor.");
                else if (r.Status == "protegido") Falar(n + " não pode ser expulso.");
                else Falar("O servidor recusou o pedido.");
            }
            else if (agora > pedidoPrazo)
            {
                DescartarPedido();
                Log("Servidor não respondeu em 4 s; pedido descartado: " + pedidoMembro.Nome);
                Falar("O servidor não respondeu. Nada foi feito.");
            }
            else return;
            pedidoId = null;
            if (fila.Count > 0) Executar(fila.Dequeue(), agora);
        }

        static string Num(double v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        static string Detalhe(List<Palavra> p) { return string.Join(" ", p.Select(x => x.T + ":" + Num(x.Conf))); }

        static readonly JavaScriptSerializer Js = new JavaScriptSerializer();

        public static List<Palavra> Interpretar(string json)
        {
            var l = new List<Palavra>();
            if (string.IsNullOrEmpty(json)) return l;
            try
            {
                object r;
                if (Js.Deserialize<Dictionary<string, object>>(json).TryGetValue("result", out r) && r is IEnumerable)
                    foreach (var o in (IEnumerable)r)
                    {
                        var w = o as Dictionary<string, object>;
                        if (w == null) continue;
                        l.Add(new Palavra
                        {
                            T = Convert.ToString(w["word"]),
                            Conf = Convert.ToDouble(w["conf"], CultureInfo.InvariantCulture),
                            Ini = Convert.ToDouble(w["start"], CultureInfo.InvariantCulture),
                            Fim = Convert.ToDouble(w["end"], CultureInfo.InvariantCulture)
                        });
                    }
            }
            catch { l.Clear(); }
            return l;
        }
    }
}
