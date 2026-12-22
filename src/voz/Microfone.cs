using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace AMS2VozExpulsar
{
    /// Captura do microfone pela API waveIn do Windows: 16 kHz, mono, 16 bits.
    sealed class Microfone : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEINCAPS { public ushort wMid, wPid; public uint vDriverVersion; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname; public uint dwFormats; public ushort wChannels, wReserved1; }

        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")] static extern int waveInGetDevCaps(IntPtr id, ref WAVEINCAPS caps, int size);
        [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, IntPtr dev, ref WAVEFORMATEX fmt, IntPtr cb, IntPtr inst, int flags);
        [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
        [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

        const int CALLBACK_EVENT = 0x50000;
        const uint WHDR_DONE = 1;
        const int NBUF = 4, BYTES = 3200; // 4 x 100 ms

        public static readonly IntPtr Padrao = new IntPtr(0xFFFFFFFFL); // WAVE_MAPPER

        IntPtr h;
        readonly AutoResetEvent evento = new AutoResetEvent(false);
        readonly IntPtr[] hdrs = new IntPtr[NBUF];
        readonly IntPtr[] dados = new IntPtr[NBUF];
        readonly int tamHdr = Marshal.SizeOf(typeof(WAVEHDR));
        public string Nome { get; private set; }

        public static List<string> Dispositivos()
        {
            var r = new List<string>();
            uint n = waveInGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                var c = new WAVEINCAPS();
                if (waveInGetDevCaps(new IntPtr(i), ref c, Marshal.SizeOf(typeof(WAVEINCAPS))) == 0) r.Add(c.szPname);
                else r.Add("Dispositivo " + i);
            }
            return r;
        }

        /// Procura um microfone pelo pedaço do nome; vazio ou não achado = padrão do Windows.
        public static IntPtr Achar(string parte, out string nome)
        {
            nome = "Padrão do Windows";
            if (string.IsNullOrWhiteSpace(parte)) return Padrao;
            var lista = Dispositivos();
            for (int i = 0; i < lista.Count; i++)
                if (lista[i].IndexOf(parte.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) { nome = lista[i]; return new IntPtr(i); }
            nome = "Padrão do Windows (\"" + parte + "\" não encontrado)";
            return Padrao;
        }

        public Microfone(IntPtr dispositivo, string nome)
        {
            Nome = nome;
            var f = new WAVEFORMATEX { wFormatTag = 1, nChannels = 1, nSamplesPerSec = 16000, wBitsPerSample = 16, nBlockAlign = 2, nAvgBytesPerSec = 32000, cbSize = 0 };
            int r = waveInOpen(out h, dispositivo, ref f, evento.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (r != 0) throw new Exception("Não consegui abrir o microfone (erro " + r + ")");
            for (int i = 0; i < NBUF; i++)
            {
                dados[i] = Marshal.AllocHGlobal(BYTES);
                hdrs[i] = Marshal.AllocHGlobal(tamHdr);
                var w = new WAVEHDR { lpData = dados[i], dwBufferLength = BYTES };
                Marshal.StructureToPtr(w, hdrs[i], false);
                waveInPrepareHeader(h, hdrs[i], tamHdr);
                waveInAddBuffer(h, hdrs[i], tamHdr);
            }
            waveInStart(h);
        }

        /// Lê blocos até 'parar' ficar verdadeiro. Chamar numa thread própria.
        public void Ler(Action<byte[], int> consumidor, Func<bool> parar)
        {
            byte[] buf = new byte[BYTES];
            int proximo = 0;
            DateTime ultimo = DateTime.Now;
            while (!parar())
            {
                evento.WaitOne(200);
                if ((DateTime.Now - ultimo).TotalSeconds > 3) throw new Exception("o microfone parou de mandar áudio");
                for (int k = 0; k < NBUF; k++)
                {
                    int i = proximo;
                    var w = (WAVEHDR)Marshal.PtrToStructure(hdrs[i], typeof(WAVEHDR));
                    if ((w.dwFlags & WHDR_DONE) == 0) break;
                    ultimo = DateTime.Now;
                    int n = (int)w.dwBytesRecorded;
                    if (n > 0) { Marshal.Copy(dados[i], buf, 0, n); consumidor(buf, n); }
                    if (parar()) return;
                    waveInAddBuffer(h, hdrs[i], tamHdr);
                    proximo = (proximo + 1) % NBUF;
                }
            }
        }

        public void Dispose()
        {
            if (h == IntPtr.Zero) return;
            waveInReset(h);
            for (int i = 0; i < NBUF; i++)
            {
                waveInUnprepareHeader(h, hdrs[i], tamHdr);
                Marshal.FreeHGlobal(hdrs[i]);
                Marshal.FreeHGlobal(dados[i]);
            }
            waveInClose(h);
            h = IntPtr.Zero;
        }
    }
}
