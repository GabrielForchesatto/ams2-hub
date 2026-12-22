using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AMS2VozExpulsar
{
    sealed class Config
    {
        public string PastaServidor = @"C:\Program Files (x86)\Steam\steamapps\common\Automobilista 2 - Dedicated Server";
        public List<string> Ativacao = new List<string> { "claude" };
        public List<string> Verbos = new List<string> { "expulsar", "expulsa", "expulse" };
        public double ConfiancaMinima = 0.80;
        public string Microfone = "";
        public int VolumeVoz = 100;
        public int VelocidadeVoz = 1;
        public List<string> Protegidos = new List<string>();
        public List<KeyValuePair<string, string>> Apelidos = new List<KeyValuePair<string, string>>();

        public string PastaTroca { get { return Path.Combine(PastaServidor, @"lua_output\voz_expulsar"); } }

        public const string Modelo = @"; AMS2 Voz Expulsar - configuração
; Depois de mudar, use ""Recarregar configuração"" no painel (ou reinicie o programa).

[geral]
; Pasta do servidor dedicado do AMS2
pasta_servidor={0}

; Palavras de ativação aceitas (separadas por vírgula). Só valem as que existem no modelo de voz.
ativacao=claude

; Verbos aceitos depois da ativação
verbos=expulsar, expulsa, expulse

; Confiança mínima (0 a 1) de cada palavra do nome. Suba se houver acerto errado; desça se não entender.
confianca_minima=0.80

; Microfone: parte do nome do dispositivo (veja a lista no painel). Vazio = padrão do Windows.
microfone=

; Voz de resposta (Microsoft Maria): volume 0-100 e velocidade -10 a 10
volume_voz=100
velocidade_voz=1

; Nomes que nunca podem ser expulsos (parte do nome no jogo, separados por vírgula). Ex.: o seu.
protegidos=

[apelidos]
; Para nomes difíceis de falar ou que o modelo não conhece:
; apelido falado = parte do nome no jogo
; bravo = xX_Br4b0
";

        public static Config Carregar(string arquivo)
        {
            var c = new Config();
            if (!File.Exists(arquivo))
            {
                File.WriteAllText(arquivo, string.Format(Modelo, c.PastaServidor), new UTF8Encoding(true));
                return c;
            }
            string secao = "";
            foreach (string bruta in File.ReadAllLines(arquivo, Encoding.UTF8))
            {
                string l = bruta.Trim();
                if (l.Length == 0 || l.StartsWith(";") || l.StartsWith("#")) continue;
                if (l.StartsWith("[") && l.EndsWith("]")) { secao = l.Substring(1, l.Length - 2).Trim().ToLowerInvariant(); continue; }
                int eq = l.IndexOf('=');
                if (eq <= 0) continue;
                string k = l.Substring(0, eq).Trim(), v = l.Substring(eq + 1).Trim();
                if (secao == "apelidos")
                {
                    if (k.Length > 0 && v.Length > 0) c.Apelidos.Add(new KeyValuePair<string, string>(Nomes.Minusculo(k), v));
                    continue;
                }
                switch (k.ToLowerInvariant())
                {
                    case "pasta_servidor": if (v.Length > 0) c.PastaServidor = v; break;
                    case "ativacao": c.Ativacao = Lista(v, true); break;
                    case "verbos": c.Verbos = Lista(v, true); break;
                    case "confianca_minima": c.ConfiancaMinima = Math.Max(0, Math.Min(1, Dbl(v, 0.80))); break;
                    case "microfone": c.Microfone = v; break;
                    case "volume_voz": c.VolumeVoz = Math.Max(0, Math.Min(100, Int(v, 100))); break;
                    case "velocidade_voz": c.VelocidadeVoz = Math.Max(-10, Math.Min(10, Int(v, 1))); break;
                    case "protegidos": c.Protegidos = Lista(v, false); break;
                }
            }
            return c;
        }

        /// Grava só a linha do microfone, preservando o resto do arquivo.
        public static void SalvarMicrofone(string arquivo, string valor)
        {
            var linhas = File.Exists(arquivo) ? File.ReadAllLines(arquivo, Encoding.UTF8).ToList() : new List<string>();
            bool achou = false;
            for (int i = 0; i < linhas.Count; i++)
                if (linhas[i].TrimStart().StartsWith("microfone=", StringComparison.OrdinalIgnoreCase)) { linhas[i] = "microfone=" + valor; achou = true; break; }
            if (!achou) linhas.Add("microfone=" + valor);
            File.WriteAllLines(arquivo, linhas, new UTF8Encoding(true));
        }

        static List<string> Lista(string v, bool minusculo)
        {
            return v.Split(',').Select(s => minusculo ? Nomes.Minusculo(s.Trim()) : s.Trim()).Where(s => s.Length > 0).ToList();
        }
        static int Int(string v, int d) { int r; return int.TryParse(v, out r) ? r : d; }
        static double Dbl(string v, double d) { double r; return double.TryParse(v.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : d; }
    }
}
