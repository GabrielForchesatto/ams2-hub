// Testes de ler e gravar o server.cfg. Rode com src\hub\teste\rodar.ps1.
// Com --servidor <pasta>, repete as mudanças numa cópia dos arquivos dessa pasta; nenhum valor dela é mostrado.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Mapa = System.Collections.Generic.Dictionary<string, object>;

static class Testes
{
    static int bons, ruins; static string temp, aqui, web;
    static void Ok(string n, bool x) { if (x) bons++; else { ruins++; Console.WriteLine("FALHOU  " + n); } }
    static string Le(string p) { return File.ReadAllText(p, Cfg.L1); }

    /// <summary>Uma pasta de servidor só para um teste. Os exemplos vão com o fim de linha do Windows, como o servidor grava: o zip do GitHub traz o do Linux.</summary>
    class Mesa
    {
        public string Pasta, Hub; public Configuracao C; static int n;
        public Mesa(string origem)
        {
            Pasta = Path.Combine(temp, "servidor" + (++n)); Hub = Path.Combine(temp, "hub" + n); Directory.CreateDirectory(Pasta); Directory.CreateDirectory(Hub);
            foreach (string f in Directory.GetFiles(origem)) { string x = Path.GetFileName(f), e = Path.GetExtension(f); if (e == ".cfg" || e == ".json") File.WriteAllText(Path.Combine(Pasta, x == "exemplo.cfg" ? "server.cfg" : x), File.ReadAllText(f, Cfg.L1).Replace("\r\n", "\n").Replace("\n", "\r\n"), Cfg.L1); }
            C = new Configuracao(Pasta, Hub, web);
        }
        public string Texto { get { return Le(Path.Combine(Pasta, "server.cfg")); } set { File.WriteAllText(Path.Combine(Pasta, "server.cfg"), value, Cfg.L1); } }
        public string Arq(string f) { return Le(Path.Combine(Pasta, f)); }
        // Pelo mesmo caminho da tela: vira JSON e volta.
        public Mapa Tela() { return Volta(C.Tela()); }
        public Mapa Valores() { return (Mapa)Tela()["valores"]; }
        public Mapa Salva(string muda) { return Volta(C.Grava(Js("{\"marca\":\"" + Tela()["marca"] + "\",\"frases\":[\"teste\"],\"muda\":" + muda + "}"))); }
        public string Erro(string muda) { string a = Texto; try { Salva(muda); return ""; } catch (Aviso x) { return Texto == a ? x.Message : "MEXEU NO ARQUIVO"; } }
    }
    static Mapa Js(string t) { return new JavaScriptSerializer { MaxJsonLength = 1 << 26 }.Deserialize<Mapa>(t); }
    static string Txt(object o) { return new JavaScriptSerializer { MaxJsonLength = 1 << 26 }.Serialize(o); }
    static Mapa Volta(object o) { return Js(Txt(o)); }

    /// <summary>As linhas que mudaram, como "-antiga" e "+nova".</summary>
    static string Dif(string a, string b)
    {
        string[] x = a.Replace("\r\n", "\n").Split('\n'), y = b.Replace("\r\n", "\n").Split('\n'); int i = 0, j = 0; while (i < x.Length && i < y.Length && x[i] == y[i]) i++; while (j < x.Length - i && j < y.Length - i && x[x.Length - 1 - j] == y[y.Length - 1 - j]) j++;
        return string.Join("|", x.Skip(i).Take(x.Length - i - j).Select(l => "-" + l.Trim()).Concat(y.Skip(i).Take(y.Length - i - j).Select(l => "+" + l.Trim())));
    }
    static void Muda(string nome, string muda, string quero) { Mesa m = new Mesa(aqui); string a = m.Texto; try { m.Salva(muda); } catch (Aviso x) { Ok(nome + ": " + x.Message, false); return; } string d = Dif(a, m.Texto); Ok(nome + "\n   veio  " + d + "\n   quero " + quero, d == quero); }
    static void Recusa(string nome, string muda, string trecho) { string e = new Mesa(aqui).Erro(muda); Ok(nome + ": \"" + e + "\"", e.Contains(trecho) && e.Contains("Nada foi salvo")); }

    static void Formato()
    {
        string t = Le(Path.Combine(aqui, "exemplo.cfg")); Cfg c = new Cfg(t);
        Ok("lê texto, número e sim/não", c.Le(c.Em("name")) == "Servidor de testes" && c.Le(c.Em("sleepActive")) == "10" && c.Le(c.Em("secure")) == "true");
        Ok("repetido vale o último", c.Le(c.Em("sessionAttributes", "QualifyLength")) == "10"); Ok("comentário não é campo", c.Em("falso") == null && c.Em("httpApiAccessLevels", "*") == null);
        Ok("vírgula que falta e que sobra", c.Em("httpApiAccessLevels").Itens.Count == 2 && c.Em("httpApiUsers").Itens.Count == 2);
        foreach (string ruim in new[] { "a : ", "a : [ 1", "a : \"x", "a 1", "a : { b : 1 ]", "a : 1.2.3", "{ a : 1 } b", "a : /* x" }) { bool f = false; try { new Cfg(ruim); } catch (FormatException) { f = true; } Ok("recusa " + ruim, f); }
        Func<string, string, string> j = (s, i) => Cfg.Junta(s, new[] { "l" }, i), x = null; x = (s, i) => Cfg.TiraItem(s, new[] { "l" }, int.Parse(i));
        Ok("junta em lista vazia", j("l : []", "1") == "l : [ 1 ]" && j("l : [ ]", "1") == "l : [ 1 ]" && j("l : [\n    // nada\n]", "1") == "l : [\n    // nada\n    1\n]");
        Ok("junta na mesma linha", j("l : [ 1, 2 ]", "3") == "l : [ 1, 2, 3 ]" && j("l : [ 1, ]", "3") == "l : [ 1, 3 ]" && j("l : [1]", "3") == "l : [1, 3]");
        Ok("junta em várias linhas", j("l : [\n  1,\n  2 // dois\n]", "3") == "l : [\n  1,\n  2, // dois\n  3\n]" && j("l : [\n  1,\n]", "3") == "l : [\n  1,\n  3,\n]");
        Ok("tira na mesma linha", x("l : [ 1, 2, 3 ]", "1") == "l : [ 1, 3 ]" && x("l : [ 1, 2 ]", "1") == "l : [ 1 ]" && x("l : [ 1, 2 ]", "0") == "l : [ 2 ]");
        Ok("tira em várias linhas", x("l : [\n  1,\n  2\n]", "1") == "l : [\n  1\n]" && x("l : [\n  1, // um\n  2\n]", "0") == "l : [\n  // um\n  2\n]" && x("l : [\n  1,\n  2,\n]", "1") == "l : [\n  1,\n]");
        Ok("acento em UTF-8", new Cfg("n : " + Cfg.Aspa("São João")).Le(new Cfg("n : " + Cfg.Aspa("São João")).Em("n")) == "São João"); Ok("campo novo no fim", Cfg.Poe("a : 1", new string[0], "b", "2") == "a : 1\r\n\r\nb : 2\r\n");
    }

    static void Gravar()
    {
        Mesa m = new Mesa(aqui); string a = m.Texto; Mapa r = m.Salva("{}"); Ok("salvar sem mudar nada deixa idêntico e não faz cópia", m.Texto == a && (string)r["copia"] == "" && !Directory.Exists(Path.Combine(m.Hub, @"dados\configuracao")));
        Muda("número", "{\"maxPlayerCount\":30}", "-maxPlayerCount : 26|+maxPlayerCount : 30"); Muda("texto com acento", "{\"name\":\"Copa São João\"}", "-name : \"Servidor de testes\"   // nome na lista|+name : \"" + Cfg.L1.GetString(Encoding.UTF8.GetBytes("Copa São João")) + "\"   // nome na lista");
        Muda("sim ou não", "{\"sportsPlay\":true}", "-sportsPlay: false|+sportsPlay: true"); Muda("lista de opções", "{\"logLevel\":\"debug\"}", "-logLevel : \"info\"|+logLevel : \"debug\""); Muda("vazio", "{\"httpApiInterface\":\"\"}", "-httpApiInterface : \"127.0.0.1\"|+httpApiInterface : \"\"");
        Muda("atributo", "{\"s.PitSpeedLimit\":60}", "-\"PitSpeedLimit\" : 100,|+\"PitSpeedLimit\" : 60,"); Muda("atributo com comentário na linha", "{\"s.MaxPlayers\":20}", "-\"MaxPlayers\" : 26, // todas|+\"MaxPlayers\" : 20, // todas");
        m = new Mesa(aqui); m.Salva("{\"s.QualifyLength\":15}"); Ok("repetido muda nas duas linhas", m.Texto.Split('\n').Count(l => l.Trim() == "\"QualifyLength\" : 15,") == 2);
        m = new Mesa(aqui); Mapa fv = m.Valores(); Ok("atributo fora do arquivo: sem valor quando não se sabe, com valor quando se sabe", fv["s.RaceWeatherSlot3"] == null && fv["s.OpponentDifficulty"] == null && Convert.ToInt32(fv["s.RaceDateProgression"]) == 0); Muda("mais fases do clima", "{\"s.RaceWeatherSlots\":2,\"s.RaceWeatherSlot2\":270338437}", "-\"RaceWeatherSlots\" : 1,|-\"RaceWeatherSlot1\" : -934211870,|+\"RaceWeatherSlots\" : 2,|+\"RaceWeatherSlot1\" : -934211870,|+\"RaceWeatherSlot2\" : 270338437,");
        Muda("atributo que não existia", "{\"s.DamageType\":3}", "+\"DamageType\" : 3,"); Muda("campo da raiz que não existia", "{\"whiteList\":[\"76561190000000007\"]}", "+whiteList : [|+76561190000000007|+]|+");
        Muda("opção ligada em Flags", "{\"f.64\":true}", "-\"Flags\" : 1773675168,|+\"Flags\" : 1773675232,"); Muda("opção mais alta vira número com sinal", "{\"f.2147483648\":true}", "-\"Flags\" : 1773675168,|+\"Flags\" : -373808480,");
        m = new Mesa(aqui); m.Salva("{\"f.2147483648\":true}"); m.Salva("{\"f.2147483648\":false}"); Ok("e volta ao mesmo número", m.Texto == a);
        m = new Mesa(aqui); m.Texto = a.Replace("1773675168", "1777869472"); m.Salva("{\"f.32\":false}"); Ok("sala com senha em Flags fica como estava", m.Texto.Contains("\"Flags\" : 1777869440,"));
        m = new Mesa(aqui); m.Salva("{\"campo\":\"multi\",\"classes\":[1101044510,1183960633]}"); Mapa v = m.Valores(); Ok("várias classes relidas", (string)v["campo"] == "multi" && Txt(v["classes"]) == "[1101044510,1183960633]" && m.Texto.Contains("\"MultiClassSlots\" : 2,") && m.Texto.Contains("\"Flags\" : 1773675680,"));
        m.Salva("{\"classes\":[1183960633]}"); Ok("uma classe a menos", Txt(m.Valores()["classes"]) == "[1183960633]" && m.Texto.Contains("\"MultiClassSlots\" : 1,"));
        m = new Mesa(aqui); m.Salva("{\"data\":\"2026-12-24\"}"); Ok("data", (string)m.Valores()["data"] == "2026-12-24"); m.Salva("{\"data\":null}"); Ok("voltar à data da pista tira as linhas", m.Texto == a);
        m = new Mesa(aqui); Ok("hora do treino fora do arquivo", m.Valores()["s.PracticeDateHour"] == null); m.Salva("{\"s.PracticeDateHour\":9}"); m.Salva("{\"s.PracticeDateHour\":null}"); Ok("hora do treino vai e volta", m.Texto == a);

        m = new Mesa(aqui); string b = m.Arq("bloqueados.cfg"); Ok("bloqueados do arquivo e do server.cfg", Txt(m.Valores()["blackList"]) == "[\"76561190000000001\",\"76561190000000002\",\"76561190000000003\",\"76561190000000009\"]");
        m.Salva("{\"blackList\":[\"76561190000000001\",\"76561190000000002\",\"76561190000000003\",\"76561190000000009\",\"76561190000000010\"]}"); Ok("bloquear vai para o arquivo", m.Texto == a && Dif(b, m.Arq("bloqueados.cfg")) == "-76561190000000003|+76561190000000003,|+76561190000000010");
        m.Salva("{\"blackList\":[\"76561190000000001\",\"76561190000000003\"]}"); Ok("desbloquear tira dos dois lugares e deixa o comentário", m.Arq("bloqueados.cfg").Contains("// fulano") && m.Texto.Contains("blackList : [ \"bloqueados.cfg\" ]") && Txt(m.Valores()["blackList"]) == "[\"76561190000000001\",\"76561190000000003\"]");

        m = new Mesa(aqui); string lastro = m.Arq("lastro.json"); Ok("lastro lido", lastro.Contains("enabled")); m.Salva("{\"ballastFile\":{\"arq\":\"lastro.json\",\"on\":true,\"todos\":0,\"quem\":[[\"76561190000000004\",35.5],[\"76561190000000006\",15],[\"76561190000000008\",10]]}}"); string n = m.Arq("lastro.json");
        Ok("lastro", m.Texto == a && n.Contains("\"enabled\": true") && n.Contains("\"76561190000000004\": 35.5,") && !n.Contains("76561190000000005") && n.Contains("\"76561190000000006\": 15,\r\n    \"76561190000000008\": 10\r\n")); Ok("lastro no resto igual", n.Contains("\"defaultBallastKg\": 0,"));
        v = (Mapa)m.Valores()["powerScalarFile"]; Ok("arquivo citado que não existe avisa", ((string)v["erro"]).Contains("não existe")); m.Salva("{\"powerScalarFile\":{\"arq\":\"potencia.json\",\"on\":true,\"todos\":1,\"quem\":[[\"76561190000000004\",0.985]]}}"); v = (Mapa)m.Valores()["powerScalarFile"]; Ok("e é criado ao salvar", (string)v["erro"] == "" && Txt(v["quem"]) == "[[\"76561190000000004\",0.985]]");
        m.Salva("{\"dragScalarFile\":{\"arq\":\"\",\"on\":true,\"todos\":1.05,\"quem\":[]}}"); Ok("arrasto fora do server.cfg entra na raiz, com o arquivo", m.Texto.EndsWith("dragScalarFile : \"driver_drag_scalar.json\"\r\n") && m.Arq("driver_drag_scalar.json").Contains("\"defaultDragScalar\": 1.05") && new Cfg(m.Texto).Em("sessionAttributes", "dragScalarFile") == null);

        Muda("desligar addon", "{\"luaApiAddons\":[\"sms_base\",\"voz_expulsar\"]}", "-\"sms_motd\","); m = new Mesa(aqui); m.Salva("{\"luaApiAddons\":[\"sms_base\",\"sms_motd\",\"voz_expulsar\",\"sms_stats\"]}"); Ok("ligar addon", Dif(a, m.Texto) == "-\"voz_expulsar\"|+\"voz_expulsar\",|+\"sms_stats\"");
        ListaAddons la = new ListaAddons(m.Pasta, "sms_stats", "// x", "antes-teste"); Ok("os Resultados veem o addon ligado aqui", la.Ativado); la.Ativa(false); Ok("e conseguem desligar", !la.Ativado && Txt(m.Valores()["luaApiAddons"]) == "[\"sms_base\",\"sms_motd\",\"voz_expulsar\"]");

        m = new Mesa(aqui); Ok("a senha da API não vai para a tela", !Txt(m.Tela()).Contains("inventada") && m.C.SenhaApi("ana") == "inventada-1"); Ok("a senha para entrar também não", !Txt(m.Tela()).Contains("senha-inventada"));
        m.Salva("{\"httpApiUsers\":[[\"ana\",null],[\"caio\",\"nova#3\"]],\"httpApiGroups\":{\"private\":[\"ana\",\"caio\"],\"admin\":[\"ana\"],\"liga\":[\"caio\"]}}"); Ok("usuários e grupos", m.C.SenhaApi("ana") == "inventada-1" && m.C.SenhaApi("caio") == "nova#3" && !m.Texto.Contains("beto") && m.Texto.Contains("\"private\" : [ \"ana\", \"caio\"],") && m.Texto.Contains("\"liga\" : [ \"caio\" ],"));
        m = new Mesa(aqui); m.Salva("{\"httpApiAccessFilters\":{\"public\":[{\"type\":\"accept\"}],\"private\":[{\"type\":\"group\",\"group\":\"private\"},{\"type\":\"ip-accept\",\"ip\":\"10.0.0.0/8\"},{\"type\":\"reject-password\"},{\"type\":\"reject\"}]}}"); Ok("regras da API com os comentários no lugar", m.Texto.Contains("{ \"type\" : \"group\", \"group\" : \"private\" },   // este PC") && m.Texto.Contains("{ \"type\" : \"reject-password\" },\r\n        { \"type\" : \"reject\" }\r\n"));
        Muda("nível de um endereço", "{\"httpApiAccessLevels\":[[\"api/help\",\"admin\"],[\"api/list*\",\"private\"],[\"status\",\"public\"]]}", "-\"api/list*\" : \"admin\"|+\"api/list*\" : \"private\",|+\"status\" : \"public\""); Muda("tirar um endereço", "{\"httpApiAccessLevels\":[[\"api/list*\",\"admin\"]]}", "-\"api/help\" : \"admin\"");
    }

    static void Recusar()
    {
        Recusa("aspas no nome", "{\"name\":\"a\\\"b\"}", "aspas"); Recusa("nome vazio", "{\"name\":\"  \"}", "preencha"); Recusa("número fora do limite", "{\"s.OpponentDifficulty\":101}", "0 a 100"); Recusa("número quebrado", "{\"sleepActive\":1.5}", "inteiro"); Recusa("texto no lugar de número", "{\"sleepActive\":\"10\"}", "inteiro"); Recusa("de 5 em 5", "{\"s.PitSpeedLimit\":63}", "5 em 5"); Recusa("abaixo de 40", "{\"s.PitSpeedLimit\":35}", "partir de 40"); Recusa("opção que não existe", "{\"s.TireWearType\":7}", "opção"); Recusa("campo que não existe", "{\"password\":\"x\"}", "desconhecido");
        Recusa("grid maior que o limite", "{\"s.GridSize\":30}", "limite de pilotos"); Recusa("vagas maiores que o grid", "{\"s.GridSize\":20}", "passam do grid"); Recusa("grid maior que a pista", "{\"s.TrackId\":1565677554}", "lugar para 20"); Recusa("portas iguais", "{\"hostPort\":27016}", "mesmo número"); Recusa("várias classes sem outra", "{\"campo\":\"multi\"}", "adicione"); Recusa("SteamID curto", "{\"blackList\":[\"123\"]}", "17 números"); Recusa("potência fora", "{\"powerScalarFile\":{\"arq\":\"potencia.json\",\"on\":true,\"todos\":1.2,\"quem\":[]}}", "0,9 a 1,1"); Recusa("nível sem regra", "{\"httpApiAccessFilters\":{\"public\":[]}}", "pelo menos uma"); Recusa("endereço errado", "{\"httpApiAccessFilters\":{\"public\":[{\"type\":\"ip-accept\",\"ip\":\"127.0.0.1\"}]}}", "192.168.0.0/24"); Recusa("usuário novo sem senha", "{\"httpApiUsers\":[[\"ana\",null],[\"beto\",null],[\"zeca\",null]]}", "falta a senha");
        Mesa m = new Mesa(aqui); m.Texto = m.Texto.Replace("\"MaxPlayers\" : 26", "\"MaxPlayers\" : 28"); m.Salva("{\"s.PitSpeedLimit\":80}"); Ok("erro que já existia não impede outra mudança", m.Texto.Contains("\"PitSpeedLimit\" : 80"));
        m = new Mesa(aqui); m.Texto = "name : \"x"; string e = ""; try { m.C.Tela(); } catch (Aviso x) { e = x.Message; } Ok("arquivo quebrado diz a linha", e.Contains("server.cfg: linha 1"));
        m = new Mesa(aqui); Mapa t = m.Tela(); m.Texto += "\r\n// mexeram por fora"; string a = m.Texto; Ok("mudou por fora: não grava", Txt(m.C.Grava(Js("{\"marca\":\"" + t["marca"] + "\",\"muda\":{\"sleepActive\":20}}"))) == "{\"mudou\":true}" && m.Texto == a);
        m = new Mesa(aqui); t = m.Tela(); m.Texto = m.Texto.Replace("senha-inventada", "outra"); Ok("trocar a senha na aba Ligar não atrapalha", m.Tela()["marca"].Equals(t["marca"]));
        m = new Mesa(aqui); a = m.Texto; string bl = m.Arq("bloqueados.cfg"); File.SetAttributes(Path.Combine(m.Pasta, "server.cfg"), FileAttributes.ReadOnly); bool f = false; try { m.Salva("{\"sleepActive\":20,\"blackList\":[]}"); } catch (Exception) { f = true; } File.SetAttributes(Path.Combine(m.Pasta, "server.cfg"), FileAttributes.Normal); Ok("se um arquivo não grava, o outro volta", f && m.Texto == a && m.Arq("bloqueados.cfg") == bl);
    }

    static void Copias()
    {
        Mesa m = new Mesa(aqui); string a = m.Texto, b = m.Arq("bloqueados.cfg"); string id = (string)m.Salva("{\"sleepActive\":20,\"blackList\":[]}")["copia"]; string d = Path.Combine(m.Hub, @"dados\configuracao\" + id); Ok("a cópia é igual ao que havia", Le(Path.Combine(d, "server.cfg")) == a && Directory.GetFiles(d, "*bloqueados.cfg").Any(f => Le(f) == b)); Ok("a cópia aparece na lista", Txt(m.Tela()["copias"]).Contains(id));
        Mapa c = Volta(m.C.Compara(id)); Ok("compara", !(bool)c["igual"] && Convert.ToInt32(((Mapa)c["valores"])["sleepActive"]) == 10); m.Texto = m.Texto.Replace("senha-inventada", "senha-de-agora"); m.C.Volta(id); Ok("volta tudo, menos a senha para entrar", m.Texto == a.Replace("senha-inventada", "senha-de-agora") && m.Arq("bloqueados.cfg") == b); Ok("voltar também guarda cópia", ((ArrayList)m.Tela()["copias"]).Count == 2);
        foreach (string ruim in new[] { "..", "2026-01-01_000000", "", null }) { bool f = false; try { m.C.Volta(ruim); } catch (Aviso) { f = true; } Ok("cópia que não existe: " + ruim, f); }
        DateTime ini = DateTime.Now.AddSeconds(2); m = new Mesa(aqui); Ok("ligado depois de salvar: nada a reiniciar", !m.C.FaltaReiniciar(ini)); m.Salva("{\"sleepActive\":20}"); Ok("mudou com o servidor ligado: precisa reiniciar", m.C.FaltaReiniciar(ini)); m.Salva("{\"sleepActive\":10}"); Ok("voltou ao que era: não precisa mais", !m.C.FaltaReiniciar(ini));
    }

    /// <summary>Muda cada campo simples, um por vez, e volta: o arquivo precisa terminar idêntico quando o campo já estava nele.</summary>
    static void Cada(string origem, string nome)
    {
        Mesa m = new Mesa(origem); string a = m.Texto; m.Salva("{}"); Ok(nome + ": idêntico sem mudança", m.Texto == a); Mapa v = m.Valores(), cat = Js(File.ReadAllText(Path.Combine(web, "campos.json"), Encoding.UTF8)); int n = 0; Cfg c = new Cfg(a);
        foreach (Mapa aba in (ArrayList)cat["abas"]) foreach (Mapa g in (ArrayList)aba["grupos"]) foreach (Mapa x in (ArrayList)g["c"])
        {
            string k = (string)x["k"], t = (string)x["t"]; object novo, era = v[k]; if (t == "sim" || t == "flag") novo = !(bool)era; else if (t == "01") novo = Convert.ToInt32(era) == 0 ? 1 : 0; else if (t == "num" && k != "s.GridSize" && k != "s.MaxPlayers" && k != "maxPlayerCount") novo = Convert.ToInt32(era) + (x.ContainsKey("passo") || k.EndsWith("Port") ? 5 : Convert.ToInt32(era) >= Convert.ToInt32(x["max"]) ? -1 : 1); else if (t == "texto" && k != "bindIP") novo = era + "x"; else continue;
            string e = m.Erro("{" + Txt(k) + ":" + Txt(novo) + "}"); Ok(nome + ": muda " + k + " " + e, e == "" && Txt(m.Valores()[k]) == Txt(novo)); m.Salva("{" + Txt(k) + ":" + Txt(era) + "}"); n++;
            bool tinha = k.StartsWith("f.") ? c.Em("sessionAttributes", "Flags") != null : k.StartsWith("s.") ? c.Em("sessionAttributes", k.Substring(2)) != null : c.Em(k) != null; if (tinha && k != "s.QualifyLength") Ok(nome + ": volta " + k, m.Texto == a || !tinha); if (!tinha) { m.Texto = a; }
        }
        Ok(nome + ": quantos campos", n >= 50);
    }

    static int Main(string[] x)
    {
        aqui = Comum.Arg(x, "--aqui"); web = Comum.Arg(x, "--web"); temp = Path.Combine(Path.GetTempPath(), "AMS2Hub-teste-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temp);
        try { Formato(); Gravar(); Recusar(); Copias(); Cada(aqui, "exemplo"); string s = Comum.Arg(x, "--servidor"); if (s != null) Cada(s, "servidor"); }
        finally { foreach (string f in Directory.GetFiles(temp, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); Directory.Delete(temp, true); }
        Console.WriteLine(bons + " passaram, " + ruins + " falharam"); return ruins == 0 ? 0 : 1;
    }
}
