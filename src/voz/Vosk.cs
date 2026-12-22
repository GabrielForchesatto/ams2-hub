using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AMS2VozExpulsar
{
    static class VoskNativo
    {
        const string L = "libvosk.dll";
        const CallingConvention C = CallingConvention.Cdecl;

        [DllImport(L, CallingConvention = C)] public static extern void vosk_set_log_level(int level);
        [DllImport(L, CallingConvention = C)] public static extern IntPtr vosk_model_new(byte[] path);
        [DllImport(L, CallingConvention = C)] public static extern void vosk_model_free(IntPtr model);
        [DllImport(L, CallingConvention = C)] public static extern int vosk_model_find_word(IntPtr model, byte[] word);
        [DllImport(L, CallingConvention = C)] public static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float rate, byte[] grammar);
        [DllImport(L, CallingConvention = C)] public static extern IntPtr vosk_recognizer_partial_result(IntPtr rec);
        [DllImport(L, CallingConvention = C)] public static extern void vosk_recognizer_set_words(IntPtr rec, int words);
        [DllImport(L, CallingConvention = C)] public static extern int vosk_recognizer_accept_waveform(IntPtr rec, byte[] data, int length);
        [DllImport(L, CallingConvention = C)] public static extern IntPtr vosk_recognizer_result(IntPtr rec);
        [DllImport(L, CallingConvention = C)] public static extern IntPtr vosk_recognizer_final_result(IntPtr rec);
        [DllImport(L, CallingConvention = C)] public static extern void vosk_recognizer_reset(IntPtr rec);
        [DllImport(L, CallingConvention = C)] public static extern void vosk_recognizer_free(IntPtr rec);

        public static byte[] Z(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            byte[] r = new byte[b.Length + 1];
            Buffer.BlockCopy(b, 0, r, 0, b.Length);
            return r;
        }

        public static string U8(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            int n = 0;
            while (Marshal.ReadByte(p, n) != 0) n++;
            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return Encoding.UTF8.GetString(b);
        }
    }

    /// Reconhecedor Vosk com gramática fechada (só aceita as frases dadas).
    sealed class Reconhecedor : IDisposable
    {
        public const float Taxa = 16000f;
        IntPtr modelo, rec;

        public Reconhecedor(string pastaModelo)
        {
            VoskNativo.vosk_set_log_level(-1);
            modelo = VoskNativo.vosk_model_new(VoskNativo.Z(pastaModelo));
            if (modelo == IntPtr.Zero) throw new Exception("Não consegui carregar o modelo de voz em " + pastaModelo);
        }

        public bool TemPalavra(string palavra)
        {
            if (string.IsNullOrEmpty(palavra)) return false;
            return VoskNativo.vosk_model_find_word(modelo, VoskNativo.Z(palavra)) >= 0;
        }

        public void DefinirGramatica(string json)
        {
            // vosk_recognizer_set_grm falha (e derruba o programa) com o reconhecedor em uso:
            // cria um novo e só então descarta o antigo.
            IntPtr novo = VoskNativo.vosk_recognizer_new_grm(modelo, Taxa, VoskNativo.Z(json));
            if (novo == IntPtr.Zero) throw new Exception("Lista de nomes recusada pelo reconhecedor");
            VoskNativo.vosk_recognizer_set_words(novo, 1);
            IntPtr velho = rec;
            rec = novo;
            if (velho != IntPtr.Zero) VoskNativo.vosk_recognizer_free(velho);
        }

        /// Há uma frase pela metade (não é hora de trocar a lista de nomes).
        public bool NoMeioDaFrase
        {
            get
            {
                if (rec == IntPtr.Zero) return false;
                string p = VoskNativo.U8(VoskNativo.vosk_recognizer_partial_result(rec));
                return p.Contains("claude") || p.Contains("expuls");
            }
        }

        /// Devolve o JSON do resultado quando uma frase termina; senão null.
        public string Alimentar(byte[] dados, int n)
        {
            if (rec == IntPtr.Zero || n <= 0) return null;
            byte[] buf = dados;
            if (n != dados.Length) { buf = new byte[n]; Buffer.BlockCopy(dados, 0, buf, 0, n); }
            int r = VoskNativo.vosk_recognizer_accept_waveform(rec, buf, n);
            return r == 1 ? VoskNativo.U8(VoskNativo.vosk_recognizer_result(rec)) : null;
        }

        public string Final()
        {
            if (rec == IntPtr.Zero) return null;
            return VoskNativo.U8(VoskNativo.vosk_recognizer_final_result(rec));
        }

        public void Reiniciar()
        {
            if (rec != IntPtr.Zero) VoskNativo.vosk_recognizer_reset(rec);
        }

        public void Dispose()
        {
            if (rec != IntPtr.Zero) { VoskNativo.vosk_recognizer_free(rec); rec = IntPtr.Zero; }
            if (modelo != IntPtr.Zero) { VoskNativo.vosk_model_free(modelo); modelo = IntPtr.Zero; }
        }
    }
}
