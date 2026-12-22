using System;

namespace AMS2VozExpulsar
{
    /// Nomes e palavras comuns que NÃO são pilotos do lobby. Entram na lista do reconhecedor para que
    /// um nome desconhecido caia aqui ("não reconheci") em vez de virar o piloto de som mais parecido.
    static class Distracoes
    {
        public static readonly string[] Palavras = (
            "adriano alan alberto alessandro alex alexandre alice aline amanda ana anderson andré andrea andreas angelo antônio arthur artur augusto " +
            "beatriz bianca benedito bernardo beto breno bruna bruno caio camila carla carlos carolina cauã celso césar cláudia cláudio cristiano daniel daniela danilo davi débora denis diego diogo douglas " +
            "eder edson eduardo elias eliane emanuel emerson enzo eric érica estevão evandro everton ezequiel fábio felipe fernanda fernando filipe flávia flávio francisco franco frederico gabriel gabriela geraldo gilberto gilson giovani guilherme gustavo " +
            "heitor helena hélio henrique hugo humberto igor isabel ivan jair jaime jairo jefferson jéssica joana joão joaquim joel jonas jonathan jorge josé juliana juliano júlio júnior kátia kevin laura leandro leonardo leonel letícia lorenzo luan lucas luciana luciano luís luiz " +
            "marcela marcelo márcia márcio marco marcos maria mariana mário marlon mateus matheus maurício mauro max michel miguel milton mirela moacir moisés murilo natália nelson nicolas nilton otávio pablo patrícia paula paulo pedro " +
            "rafael rafaela ramon raul regina reinaldo renan renata renato ricardo robert roberta roberto robson rodolfo rodrigo rogério romário ronaldo rubens samuel sandra sandro saulo sebastião sérgio silas sílvia sílvio simone thiago tiago tomás valdir valter vanessa vera vicente victor vinícius vitor vitória wagner walter wellington wesley william wilson yago yuri " +
            "almeida alves andrade araújo barbosa barros batista borges braga brito campos cardoso carvalho castro correia costa cruz cunha dias duarte farias fernandes ferreira fonseca freitas garcia gomes gonçalves lima lopes machado marques martins medeiros melo mendes miranda monteiro moraes moreira moura nascimento neves nogueira nunes oliveira pacheco pereira pinto pires ramos reis ribeiro rocha rodrigues santana santos silva silveira soares souza sousa teixeira torres vargas vasconcelos vieira xavier " +
            "moto minuto mito muito oito depois agora carro curva pista volta esse aquele cara todo mundo alguém ninguém ele ela você"
        ).Split(' ');
    }
}