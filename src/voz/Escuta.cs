using System;

namespace AMS2VozExpulsar
{
    /// Uma frase que o reconhecedor fechou, com o som dos últimos segundos para recortar o nome.
    sealed class Ouvido
    {
        public string Json;
        public short[] Audio;
        /// Posição (em amostras desde que o programa começou a ouvir) do primeiro som de Audio e do fim.
        public long AudioIni, Fim;
        /// Posição do tempo 0 do reconhecedor (os tempos das palavras contam a partir dele).
        public long Base;

        public long Posicao(double segundos) { return Base + (long)(segundos * Reconhecedor.Taxa); }

        /// O som entre duas posições (corta no que estiver guardado).
        public short[] Trecho(long ini, long fim)
        {
            ini = Math.Max(ini, AudioIni); fim = Math.Min(fim, Fim);
            if (fim <= ini) return new short[0];
            var r = new short[fim - ini];
            Array.Copy(Audio, ini - AudioIni, r, 0, r.Length);
            return r;
        }
    }

    /// O reconhecedor mais a fita com o som que ele ouviu.
    sealed class Escuta
    {
        const int Guardar = 16000 * 12; // 12 s
        /// Silêncio depois de uma fala que o reconhecedor não fechou: fecha à força.
        const int SilencioParaFechar = 16000 * 12 / 10; // 1,2 s
        readonly Reconhecedor rec;
        readonly short[] fita = new short[Guardar];
        long total, baseRec, ultimaFala = -1, ultimoFechamento;
        double piso = 200; // nível do ruído de fundo (amplitude média)

        public Escuta(Reconhecedor r) { rec = r; }

        public bool NoMeioDaFrase { get { return rec.NoMeioDaFrase; } }

        /// Reconhecedor novo: o tempo dele começa do zero.
        public void DefinirGramatica(string json) { rec.DefinirGramatica(json); baseRec = total; ultimoFechamento = total; ultimaFala = -1; }

        /// O reconhecedor descarta a frase, mas continua contando o tempo.
        public void Reiniciar() { rec.Reiniciar(); ultimoFechamento = total; ultimaFala = -1; }

        public Ouvido Alimentar(byte[] buf, int n)
        {
            double soma = 0;
            int k = n / 2;
            for (int i = 0; i + 1 < n; i += 2)
            {
                short s = (short)(buf[i] | (buf[i + 1] << 8));
                fita[(total++) % Guardar] = s;
                soma += Math.Abs((int)s);
            }
            double media = k > 0 ? soma / k : 0;
            // Ruído de fundo: desce rápido, sobe devagar.
            piso = media < piso ? media : piso + (media - piso) * 0.02;
            if (media > Math.Max(piso * 4, 150)) ultimaFala = total;

            string json = rec.Alimentar(buf, n);
            if (json != null) return Fechar(json);
            // Nome que o reconhecedor não conhece não fecha a frase sozinho: depois de 1,2 s de silêncio, fecha.
            if (ultimaFala > ultimoFechamento && total - ultimaFala >= SilencioParaFechar) return Fechar(rec.Final());
            return null;
        }

        public Ouvido Final() { return Fechar(rec.Final()); }

        Ouvido Fechar(string json)
        {
            ultimoFechamento = total;
            long ini = Math.Max(0, total - Guardar);
            var a = new short[total - ini];
            for (long p = ini; p < total; p++) a[p - ini] = fita[p % Guardar];
            return new Ouvido { Json = json, Audio = a, AudioIni = ini, Fim = total, Base = baseRec };
        }
    }
}
