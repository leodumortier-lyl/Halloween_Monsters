using System;
using System.Collections.Generic;
using System.Linq;
using HalloweenMonster.Core;

// Simule des parties 100 % bots pour vérifier que le moteur tient la route (sans Unity).
// Lancer : dotnet run --project Tools/Simulation
static class Program
{
    static int Main(string[] args)
    {
        int games = args.Length > 0 ? int.Parse(args[0]) : 500;
        int errors = 0;
        var rounds = new List<int>();
        var eliminations = 0;
        var winnerVP = new List<float>();

        for (int s = 0; s < games; s++)
        {
            var rng = new Random(s);
            int n = rng.Next(3, 12);
            var cfg = new GameConfig
            {
                Seed = s,
                HiddenRuleEnabled = s % 2 == 0,
                BotsUseHiddenRule = s % 4 == 0,
                BotSkill = s % 3,
                MaxRounds = 12,
            };
            var players = new List<(string, bool, int)>();
            for (int i = 0; i < n; i++)
            {
                int alliance = -1;
                if (i < 3 && n >= 6) alliance = 0;
                else if (i < 6 && n >= 9) alliance = 1;
                players.Add(("Bot" + i, true, alliance));
            }

            try
            {
                var g = new GameEngine(cfg, players);
                int totalMonsterVP = g.Battlefield.Sum(m => m.Def.Hp) + g.Queue.Sum(m => m.Def.Hp);
                int guard = 0;
                while (g.Phase != Phase.GameOver && guard++ < 50)
                {
                    // Transferts aléatoires dans les alliances
                    foreach (var p in g.Alive().Where(p => p.AllianceId >= 0).ToList())
                    {
                        var mate = g.AllianceMembers(p.AllianceId).FirstOrDefault(m => m.Id != p.Id);
                        if (mate != null && rng.Next(4) == 0) g.TransferVP(p.Id, mate.Id, rng.Next(1, 4));
                    }
                    g.EndTransferPhase();
                    if (!g.AllSubmitted()) throw new Exception("Tous les bots n'ont pas joué.");
                    g.Resolve();
                    Check(g);
                    if (g.Phase == Phase.Results) g.NextRound();
                }
                if (g.Phase != Phase.GameOver) throw new Exception("La partie ne se termine pas.");
                rounds.Add(g.Round);
                eliminations += g.Players.Count(p => !p.Alive);
                winnerVP.Add(g.FinalScores.First().Score);

                // Conservation : PV totaux = 5*n + PV des monstres vaincus (les éliminations transfèrent, n'en créent pas)
                int killedVP = totalMonsterVP - g.Battlefield.Where(m => m != null).Sum(m => m.Def.Hp) - g.Queue.Sum(m => m.Def.Hp);
                int sumVP = g.Players.Sum(p => p.VP);
                if (sumVP > 5 * n + killedVP)
                    throw new Exception("PV créés à partir de rien : " + sumVP + " > " + (5 * n + killedVP));

                if (s == 0)
                {
                    Console.WriteLine("--- Journal de la partie 0 ---");
                    foreach (var l in g.SecretLog.Take(40)) Console.WriteLine(l);
                    Console.WriteLine("...");
                    foreach (var f in g.FinalScores) Console.WriteLine(f.Player.Name + " score=" + f.Score + " pieces=" + f.Player.Pieces + (f.Winner ? " WIN" : ""));
                }
            }
            catch (Exception e)
            {
                errors++;
                if (errors < 5) Console.WriteLine("Partie " + s + " : " + e);
            }
        }

        Console.WriteLine();
        Console.WriteLine(games + " parties, " + errors + " erreurs");
        if (rounds.Count > 0)
        {
            Console.WriteLine("Rounds : moyenne " + rounds.Average().ToString("0.0") + ", min " + rounds.Min() + ", max " + rounds.Max());
            Console.WriteLine("Éliminations totales : " + eliminations);
            Console.WriteLine("Score gagnant moyen : " + winnerVP.Average().ToString("0.0"));
        }
        return errors == 0 ? 0 : 1;
    }

    static void Check(GameEngine g)
    {
        foreach (var p in g.Players)
        {
            if (p.Alive && p.VP < 0) throw new Exception(p.Name + " a des PV négatifs.");
            if (p.Pieces < 0) throw new Exception(p.Name + " a des Pieces négatives.");
        }
        foreach (var m in g.Battlefield)
            if (m != null && (m.Hp <= 0 || m.Hp > m.Def.Hp)) throw new Exception("PV de monstre incohérents : " + m.Def.Name + " " + m.Hp);
        if (g.TurnOrder.Distinct().Count() != g.TurnOrder.Count) throw new Exception("Ordre du tour en double.");
    }
}
