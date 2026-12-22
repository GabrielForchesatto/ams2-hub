// Servidor de mentira para experimentar o AMS2 Hub sem o servidor dedicado: não abre rede nem Steam.
// Regrava a lista de pilotos (inventados) a cada 5 s, como faz o addon voz_expulsar, e responde aos pedidos de expulsão.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

static class ServidorFalso
{
    static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
    static void Main()
    {
        string pasta = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"lua_output\voz_expulsar"), pedido = Path.Combine(pasta, "pedido.txt"), atendido = "";
        Directory.CreateDirectory(pasta);
        List<string> pilotos = new List<string> { "Lobo Azul", "Carla Nogueira", "Beto Faísca", "M. Andrade", "Trovão 77", "Nina Prado", "xX_Br4b0_Xx", "Kart Velho", "Organizador" };
        File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, @"lua_output\sms_incidents\carregado.txt"), "versao=2.2\nhora=0\nmodo=registrar\nlimite=19\n#fim\n", Utf8);
        Console.OutputEncoding = Utf8; Console.WriteLine("Servidor de exemplo ligado, sem rede. Pare pelo AMS2 Hub ou com Ctrl+C.");
        for (int n = 0; ; n++)
        {
            if (n % 10 == 0) File.WriteAllText(Path.Combine(pasta, "membros.txt"), string.Join("", pilotos.Select((p, i) => (100 + i) + "\t" + p + "\t" + (i == 0 ? 1 : 0) + "\n")) + "#fim\n", Utf8);
            try
            {
                string[] c = File.Exists(pedido) ? File.ReadAllText(pedido, Encoding.UTF8).Trim().Split('\t') : new string[0];
                if (c.Length == 3 && c[0] != atendido) { atendido = c[0]; bool ok = pilotos.Contains(c[2]); File.WriteAllText(Path.Combine(pasta, "resposta.txt"), c[0] + "\t" + (ok ? "ok" : "nao_encontrado") + "\t" + c[2] + "\n#fim\n", Utf8); Console.WriteLine("Pedido de expulsão: " + c[2] + (ok ? " (atendido)" : " (não está no lobby)")); }
            }
            catch (IOException) { }
            Thread.Sleep(500);
        }
    }
}
