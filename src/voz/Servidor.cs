using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace AMS2VozExpulsar
{
    sealed class Membro
    {
        public long RefId;
        public string Nome;
        public bool Host;
    }

    sealed class Resposta
    {
        public string Id, Status, Nome;
    }

    /// Troca de arquivos com o addon Lua voz_expulsar do servidor dedicado.
    sealed class Servidor
    {
        readonly string pasta;
        DateTime ultimaData = DateTime.MinValue;
        long ultimoTamanho = -1;

        public Servidor(string pastaTroca)
        {
            pasta = pastaTroca;
            try { Directory.CreateDirectory(pasta); } catch { }
            DescartarPedido(); // pedido que tenha sobrado de uma execução anterior
        }

        string Arq(string nome) { return Path.Combine(pasta, nome); }

        /// Momento da última atualização da lista pelo addon (o addon regrava a cada 10 s).
        public DateTime UltimoSinal
        {
            get { try { var f = new FileInfo(Arq("membros.txt")); return f.Exists ? f.LastWriteTime : DateTime.MinValue; } catch { return DateTime.MinValue; } }
        }

        public bool AddonAtivo { get { return (DateTime.Now - UltimoSinal).TotalSeconds < 25; } }

        /// Devolve a lista nova se o arquivo mudou; null se nada mudou.
        public List<Membro> LerMembrosSeMudou()
        {
            var f = new FileInfo(Arq("membros.txt"));
            if (!f.Exists) { if (ultimoTamanho != -2) { ultimoTamanho = -2; return new List<Membro>(); } return null; }
            if (f.LastWriteTime == ultimaData && f.Length == ultimoTamanho) return null;
            string[] linhas = null;
            for (int t = 0; t < 3 && linhas == null; t++)
            {
                try { linhas = File.ReadAllLines(f.FullName, Encoding.UTF8); }
                catch (IOException) { Thread.Sleep(30); }
            }
            if (linhas == null) return null;
            // O addon grava direto (o servidor não deixa renomear); "#fim" marca a gravação completa.
            if (linhas.Length == 0 || linhas[linhas.Length - 1].Trim() != "#fim") return null;
            ultimaData = f.LastWriteTime; ultimoTamanho = f.Length;
            return Interpretar(linhas);
        }

        public static List<Membro> Interpretar(IEnumerable<string> linhas)
        {
            var r = new List<Membro>();
            foreach (string l in linhas)
            {
                if (l.StartsWith("#")) continue;
                var p = l.Split('\t');
                long id;
                if (p.Length >= 2 && long.TryParse(p[0], out id) && p[1].Trim().Length > 0)
                    r.Add(new Membro { RefId = id, Nome = p[1], Host = p.Length >= 3 && p[2].Trim() == "1" });
            }
            return r;
        }

        public string PedirExpulsao(Membro m)
        {
            string id = DateTime.Now.Ticks.ToString();
            string tmp = Arq("pedido.tmp"), fim = Arq("pedido.txt");
            File.WriteAllText(tmp, id + "\t" + m.RefId + "\t" + m.Nome + "\n", new UTF8Encoding(false));
            if (File.Exists(fim)) File.Delete(fim);
            File.Move(tmp, fim);
            return id;
        }

        /// Cancela um pedido que o addon ainda não pegou (para não disparar depois).
        public void DescartarPedido()
        {
            try { File.Delete(Arq("pedido.txt")); } catch { }
        }

        public Resposta LerResposta(string id)
        {
            try
            {
                string a = Arq("resposta.txt");
                if (!File.Exists(a)) return null;
                var linhas = File.ReadAllLines(a, Encoding.UTF8);
                if (linhas.Length < 2 || linhas[linhas.Length - 1].Trim() != "#fim") return null;
                var p = linhas[0].Split('\t');
                if (p.Length >= 2 && p[0] == id)
                {
                    DescartarPedido(); // o addon não consegue apagar; ele lembra o id, e nós limpamos
                    return new Resposta { Id = p[0], Status = p[1], Nome = p.Length >= 3 ? p[2] : "" };
                }
            }
            catch (IOException) { }
            return null;
        }
    }
}
