// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

// Harness de consola: controles cientificos, benchmark de politicas y
// entrenamiento completo FUERA de Unity, con el mismo codigo C# puro del juego.
//
// Uso:
//   dotnet run -c Release              -> controles + benchmark base + entrenamiento 2 etapas + benchmark final
//   dotnet run -c Release -- checks    -> solo controles rapidos
//   dotnet run -c Release -- benchmark -> solo benchmark del campeon guardado vs Tremaux vs BFS-oracle
public static class Program
{
    static int failures = 0;

    const int TestSeedBase = 2_000_000; // semillas de TEST: jamas vistas en entrenamiento ni validacion
    const int TestMazes = 200;

    public static int Main(string[] args)
    {
        bool onlyChecks = Array.IndexOf(args, "checks") >= 0;
        bool onlyBenchmark = Array.IndexOf(args, "benchmark") >= 0;

        Console.WriteLine("=== ArturoMaze :: objetivo: igualar a A* (exito 100%, maxima eficiencia) ===\n");

        if (onlyBenchmark)
        {
            RunBaselineBenchmark();
            return 0;
        }

        RunChecks();

        if (failures > 0)
        {
            Console.WriteLine($"\n*** {failures} control(es) fallaron. No se entrena hasta corregirlos. ***");
            return 1;
        }

        Console.WriteLine("\nTodos los controles pasaron.");
        if (onlyChecks) return 0;

        RunBaselineBenchmark();
        RunTwoStageTraining();
        return 0;
    }

    // ─────────────────────────────────────────────────────────────
    // CONTROLES
    // ─────────────────────────────────────────────────────────────

    static void Check(string name, bool condition, string detail = "")
    {
        if (condition)
        {
            Console.WriteLine($"  [OK]    {name}");
        }
        else
        {
            Console.WriteLine($"  [FALLO] {name} {detail}");
            failures++;
        }
    }

    static void RunChecks()
    {
        Console.WriteLine("-- Controles del entorno --");

        bool solvable = true;
        for (int seed = 0; seed < 100 && solvable; seed++)
        {
            var m = new SimMaze(21, 21, seed);
            solvable = m.DistToKey[m.StartX, m.StartY] >= 0 && m.DistToExit[m.KeyX, m.KeyY] >= 0;
        }
        Check("100 laberintos resolubles (inicio->llave->salida via BFS)", solvable);

        var a = new SimMaze(21, 21, 777);
        var b = new SimMaze(21, 21, 777);
        bool identical = a.KeyX == b.KeyX && a.KeyY == b.KeyY;
        for (int x = 0; x < 21 && identical; x++)
            for (int y = 0; y < 21 && identical; y++)
                identical = a.Grid[x, y] == b.Grid[x, y];
        Check("Reproducibilidad: misma semilla => mismo laberinto", identical);

        int oracleWins = 0;
        const int oracleTotal = 50;
        for (int seed = 0; seed < oracleTotal; seed++)
        {
            var maze = new SimMaze(21, 21, seed);
            var r = RunOracle(maze, 21 * 21 * 2);
            if (r.Won) oracleWins++;
        }
        Check($"Oraculo BFS gana 50/50 con mascara+slide+no-regreso (gano {oracleWins})", oracleWins == oracleTotal);

        // El rescate Tremaux hace la politica COMPLETA: cualquier cerebro
        // (incluso aleatorio) debe terminar ganando con presupuesto generoso.
        int rescueWins = 0;
        var rngRescue = new Random(123);
        for (int seed = 0; seed < 20; seed++)
        {
            var maze = new SimMaze(21, 21, 500 + seed);
            var brain = new Brain(rngRescue);
            var r = MazeEpisode.RunBrain(maze, brain, 21 * 21 * 12, legacyEncoding: false, useRescue: true);
            if (r.Won) rescueWins++;
        }
        Check($"Garantia anti-bucle: cerebro ALEATORIO + rescate gana 20/20 con presupuesto amplio (gano {rescueWins})",
              rescueWins == 20);

        Console.WriteLine("\n-- Controles de la red --");

        var testBrain = new Brain(new Random(5));
        float[] inputs = new float[16];
        var rng = new Random(7);
        for (int i = 0; i < 16; i++) inputs[i] = (float)rng.NextDouble() * 2f - 1f;
        Check("Determinismo: Think(x) == Think(x)", SameOutputs(testBrain.Think(inputs), testBrain.Think(inputs)));

        var clon = testBrain.Clone();
        clon.Mutate(1f, 0.5f, new Random(11));
        Check("Clon independiente: mutar el clon no altera al original",
              !SameOutputs(testBrain.Think(inputs), clon.Think(inputs)));

        var reloaded = Brain.FromData(testBrain.ToData());
        Check("Roundtrip ToData/FromData conserva el comportamiento",
              SameOutputs(testBrain.Think(inputs), reloaded.Think(inputs)));

        Console.WriteLine("\n-- Controles del fitness --");

        var mazeF = new SimMaze(21, 21, 11);
        var winR = RunOracle(mazeF, 21 * 21 * 2);
        var quieto = new MazeEpisode(mazeF, 21 * 21 * 2);
        Check("Victoria puntua >= 2 y quedarse quieto puntua 0",
              winR.Score >= 2f && MazeEpisode.ScoreOf(quieto) == 0f,
              $"(win={winR.Score:F2}, quieto={MazeEpisode.ScoreOf(quieto):F2})");

        // El oraculo casi-optimo debe puntuar cerca de 3.0: el fitness nuevo
        // premia eficiencia, no solo ganar.
        Check($"Fitness de eficiencia: oraculo BFS puntua >= 2.8 (real: {winR.Score:F2})", winR.Score >= 2.8f);

        Console.WriteLine("\n-- Control de aprendizaje (smoke test 11x11) --");

        var smokeConfig = new EvolutionConfig
        {
            PopulationSize = 60,
            MazeWidth = 11,
            MazeHeight = 11,
            MazesPerGeneration = 3,
            ValidationMazes = 15,
            MasterSeed = 42
        };
        var smokeEngine = new EvolutionEngine(smokeConfig);
        GenerationStats firstGen = smokeEngine.RunGeneration();
        GenerationStats lastGen = firstGen;
        for (int g = 0; g < 39; g++)
            lastGen = smokeEngine.RunGeneration();
        ValidationStats smokeVal = smokeEngine.ValidateBestAndUpdateChampion();

        Check($"Evolucion mejora fitness medio en 40 gens ({firstGen.MeanFitness:F3} -> {lastGen.MeanFitness:F3})",
              lastGen.MeanFitness > firstGen.MeanFitness);
        Check($"Campeon consigue llave en >30% de laberintos 11x11 held-out (real: {smokeVal.KeyRate:P0})",
              smokeVal.KeyRate > 0.3f);
    }

    static bool SameOutputs(float[] x, float[] y)
    {
        for (int i = 0; i < x.Length; i++)
            if (x[i] != y[i]) return false;
        return true;
    }

    // ─────────────────────────────────────────────────────────────
    // POLITICAS DE REFERENCIA
    // ─────────────────────────────────────────────────────────────

    static readonly int[] DirX = { 0, 0, -1, 1 };
    static readonly int[] DirY = { 1, -1, 0, 0 };

    // Oraculo offline (referencia A*): desciende el gradiente BFS con las
    // reglas exactas del juego. Camino practicamente optimo.
    static EpisodeResult RunOracle(SimMaze maze, int budget)
    {
        var ep = new MazeEpisode(maze, budget);
        while (!ep.Finished)
        {
            int[,] dist = ep.HasKey ? maze.DistToExit : maze.DistToKey;
            bool[] valid = ep.ValidActions();

            int action = -1;
            int best = int.MaxValue;
            for (int aIdx = 0; aIdx < 4; aIdx++)
            {
                if (!valid[aIdx]) continue;
                int nx = ep.X + DirX[aIdx], ny = ep.Y + DirY[aIdx];
                int d = dist[nx, ny];
                if (d >= 0 && d < best) { best = d; action = aIdx; }
            }
            if (action < 0) break;
            ep.StepAction(action);
        }
        return ep.ToResult();
    }

    // Tremaux determinista puro (sin NN): siempre el vecino valido con menos
    // visitas raw. Es el techo de lo que dan los INPUTS de visitas sin aprender.
    static EpisodeResult RunTremaux(SimMaze maze, int budget)
    {
        var ep = new MazeEpisode(maze, budget);
        while (!ep.Finished)
        {
            bool[] valid = ep.ValidActions();
            int action = -1;
            int best = int.MaxValue;
            for (int aIdx = 0; aIdx < 4; aIdx++)
            {
                if (!valid[aIdx]) continue;
                int nv = ep.RawVisits(ep.X + DirX[aIdx], ep.Y + DirY[aIdx]);
                if (nv < best) { best = nv; action = aIdx; }
            }
            if (action < 0) break;
            ep.StepAction(action);
        }
        return ep.ToResult();
    }

    // ─────────────────────────────────────────────────────────────
    // BENCHMARK
    // ─────────────────────────────────────────────────────────────

    class BenchRow
    {
        public string Name;
        public int Wins, Keys;
        public List<float> Efficiencies = new List<float>();
        public List<int> StepsWon = new List<int>();
        public int LoopEpisodes;      // episodios con MaxVisits >= 10 (sintoma de bucle severo)
        public long TotalBacktrack;
    }

    static void RunBenchmark(string title, List<(string name, Func<SimMaze, int, EpisodeResult> policy)> policies,
                             int budgetFactor = 2)
    {
        Console.WriteLine($"\n=== BENCHMARK: {title} ({TestMazes} laberintos 21x21 de test, semillas {TestSeedBase}+) ===\n");

        var rows = new List<BenchRow>();
        int budget = 21 * 21 * budgetFactor;

        foreach (var (name, policy) in policies)
        {
            var row = new BenchRow { Name = name };
            for (int i = 0; i < TestMazes; i++)
            {
                var maze = new SimMaze(21, 21, TestSeedBase + i);
                EpisodeResult r = policy(maze, budget);
                if (r.Won) { row.Wins++; row.Efficiencies.Add(r.Efficiency); row.StepsWon.Add(r.Steps); }
                if (r.GotKey) row.Keys++;
                if (r.MaxVisits >= 10) row.LoopEpisodes++;
                row.TotalBacktrack += r.BacktrackWithKey;
            }
            rows.Add(row);
        }

        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine($"{"politica",-22} {"win",7} {"llave",7} {"eff_med",9} {"eff_p10",9} {"bucles>=10v",12} {"backtrack/ep",13}");
        var csv = new List<string> { "policy,win_rate,key_rate,median_eff,p10_eff,loop_episodes,backtrack_per_ep" };

        foreach (var row in rows)
        {
            float winRate = (float)row.Wins / TestMazes;
            float keyRate = (float)row.Keys / TestMazes;
            float medEff = EvolutionEngine.Median(row.Efficiencies);
            float p10 = Percentile(row.Efficiencies, 0.10f);
            float backPerEp = (float)row.TotalBacktrack / TestMazes;

            Console.WriteLine($"{row.Name,-22} {winRate,7:P1} {keyRate,7:P1} {medEff,9:F3} {p10,9:F3} {row.LoopEpisodes,12} {backPerEp,13:F1}");
            csv.Add(string.Format(ci, "{0},{1:F4},{2:F4},{3:F4},{4:F4},{5},{6:F2}",
                                  row.Name, winRate, keyRate, medEff, p10, row.LoopEpisodes, backPerEp));
        }

        string logDir = GetLogDir();
        string path = Path.Combine(logDir, $"benchmark_{SanitizeFileName(title)}.csv");
        File.WriteAllLines(path, csv);
        Console.WriteLine($"\nCSV: {path}");
    }

    static float Percentile(List<float> values, float p)
    {
        if (values.Count == 0) return 0f;
        var sorted = new List<float>(values);
        sorted.Sort();
        int idx = (int)Math.Clamp(Math.Floor(p * (sorted.Count - 1)), 0, sorted.Count - 1);
        return sorted[idx];
    }

    static void RunBaselineBenchmark()
    {
        var policies = new List<(string, Func<SimMaze, int, EpisodeResult>)>
        {
            ("BFS_oracle(ref_A*)", (m, b) => RunOracle(m, b)),
            ("Tremaux_puro", (m, b) => RunTremaux(m, b))
        };

        Brain oldChampion = TryLoadBrain("arturo_console_wr100.json");
        if (oldChampion != null)
        {
            // El campeon viejo se entreno con codificacion legacy y sin rescate:
            // se evalua en SUS condiciones para que la linea base sea honesta.
            policies.Insert(0, ("Champion_v1(legacy)", (m, b) =>
                MazeEpisode.RunBrain(m, oldChampion, b, legacyEncoding: true, useRescue: false)));
        }
        else
        {
            Console.WriteLine("(No se encontro arturo_console_wr100.json: benchmark base solo con referencias.)");
        }

        // Campeon v2 si existe (entrenamiento previo): presupuesto normal y amplio.
        // En Unity NO hay limite de pasos, asi que el presupuesto amplio refleja
        // mejor la garantia de completitud del rescate en juego real.
        Brain v2 = TryLoadLatestV2();
        if (v2 != null)
        {
            policies.Insert(0, ("Champion_v2", (m, b) => MazeEpisode.RunBrain(m, v2, b)));
            policies.Insert(1, ("Champion_v2(presu_4x)", (m, b) => MazeEpisode.RunBrain(m, v2, 21 * 21 * 4)));
        }

        RunBenchmark("linea_base", policies);
    }

    static Brain TryLoadLatestV2()
    {
        string dir = GetBrainsDir();
        if (!Directory.Exists(dir)) return null;
        string[] files = Directory.GetFiles(dir, "arturo_v2_*.json");
        if (files.Length == 0) return null;
        Array.Sort(files, (x, y) => File.GetLastWriteTimeUtc(y).CompareTo(File.GetLastWriteTimeUtc(x)));
        return TryLoadBrain(Path.GetFileName(files[0]));
    }

    // ─────────────────────────────────────────────────────────────
    // ENTRENAMIENTO EN 2 ETAPAS
    // ─────────────────────────────────────────────────────────────

    static void RunTwoStageTraining()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string logDir = GetLogDir();

        // ── ETAPA 1: robustez (desde cero, codificacion nueva, fitness eficiencia) ──
        Console.WriteLine("\n=== ETAPA 1: entrenamiento desde cero (objetivo: win 100% en validacion) ===\n");

        var cfg1 = new EvolutionConfig
        {
            PopulationSize = 150,
            MazeWidth = 21,
            MazeHeight = 21,
            MazesPerGeneration = 4,
            ValidationMazes = 30,
            MasterSeed = 12345,
            StepBudgetFactor = 2f
        };
        var engine1 = new EvolutionEngine(cfg1);
        var csv1 = new List<string> { EvolutionEngine.CsvHeader };

        RunStage(engine1, csv1, maxGens: 1500, validateEvery: 25,
                 stopWhen: s => s.WinRate >= 1f, label: "etapa1");

        File.WriteAllLines(Path.Combine(logDir, "train_stage1.csv"), csv1);

        if (!engine1.HasChampion)
        {
            Console.WriteLine("Etapa 1 sin campeon. Abortando.");
            return;
        }
        Console.WriteLine($"\nCampeon etapa 1 (gen {engine1.ChampionStats.Generation}): " +
                          $"win {engine1.ChampionStats.WinRate:P1}, eff mediana {engine1.ChampionStats.MedianEfficiency:F3}");

        // ── ETAPA 2: fine-tune de eficiencia desde el campeon ──
        Console.WriteLine("\n=== ETAPA 2: fine-tune de eficiencia (presupuesto 1.5x, mutacion fina, seleccion por eff) ===\n");

        var cfg2 = new EvolutionConfig
        {
            PopulationSize = 150,
            MazeWidth = 21,
            MazeHeight = 21,
            MazesPerGeneration = 6,        // mas laberintos por gen: menos varianza al comparar eficiencias
            ValidationMazes = 30,
            MasterSeed = 54321,
            StepBudgetFactor = 1.5f,       // presion temporal: menos margen para vagar
            SigmaFine = 0.05f,             // refinamiento fino alrededor del campeon
            WildFraction = 0.1f
        };
        var seeds = new List<Brain> { engine1.Champion, engine1.BestOfLastGeneration };
        var engine2 = new EvolutionEngine(cfg2, seeds);
        var csv2 = new List<string> { EvolutionEngine.CsvHeader };

        // Arrancar el campeon de la etapa 2 desde el de la etapa 1 (re-validado
        // en las condiciones de la etapa 2) para nunca retroceder.
        engine2.ConsiderChampion(engine1.Champion);

        RunStage(engine2, csv2, maxGens: 1200, validateEvery: 25,
                 stopWhen: null, label: "etapa2");

        File.WriteAllLines(Path.Combine(logDir, "train_stage2.csv"), csv2);
        sw.Stop();

        Brain finalChampion = engine2.HasChampion ? engine2.Champion : engine1.Champion;
        Console.WriteLine($"\nTiempo total de entrenamiento: {sw.Elapsed.TotalMinutes:F1} min");

        // ── BENCHMARK FINAL en 200 laberintos de TEST ──
        var policies = new List<(string, Func<SimMaze, int, EpisodeResult>)>
        {
            ("Champion_v2(nuevo)", (m, b) => MazeEpisode.RunBrain(m, finalChampion, b)),
            ("Champion_v2_sin_resc", (m, b) => MazeEpisode.RunBrain(m, finalChampion, b, false, useRescue: false)),
            ("Tremaux_puro", (m, b) => RunTremaux(m, b)),
            ("BFS_oracle(ref_A*)", (m, b) => RunOracle(m, b))
        };

        Brain oldChampion = TryLoadBrain("arturo_console_wr100.json");
        if (oldChampion != null)
            policies.Insert(2, ("Champion_v1(legacy)", (m, b) =>
                MazeEpisode.RunBrain(m, oldChampion, b, legacyEncoding: true, useRescue: false)));

        RunBenchmark("final", policies);

        SaveChampionJson(finalChampion, engine2.HasChampion ? engine2.ChampionStats : engine1.ChampionStats);
    }

    static void RunStage(EvolutionEngine engine, List<string> csv, int maxGens, int validateEvery,
                         Func<ValidationStats, bool> stopWhen, string label)
    {
        for (int g = 1; g <= maxGens; g++)
        {
            GenerationStats stats = engine.RunGeneration();
            ValidationStats? val = null;

            if (g % validateEvery == 0)
            {
                ValidationStats v = engine.ValidateBestAndUpdateChampion();
                val = v;
                Console.WriteLine($"[{label}] gen {engine.Generation,5} | fit {stats.BestFitness:F3} | media {stats.MeanFitness:F3} | " +
                                  $"win pop {stats.PopWinRate,6:P1} | VAL: win {v.WinRate,6:P1}  eff_med {v.MedianEfficiency:F3} | " +
                                  $"CAMPEON: win {engine.ChampionStats.WinRate:P0} eff {engine.ChampionStats.MedianEfficiency:F3}");

                if (stopWhen != null && engine.HasChampion && stopWhen(engine.ChampionStats))
                {
                    csv.Add(EvolutionEngine.CsvLine(stats, val));
                    Console.WriteLine($"[{label}] objetivo alcanzado en gen {engine.Generation}.");
                    return;
                }
            }

            csv.Add(EvolutionEngine.CsvLine(stats, val));
        }
    }

    // ─────────────────────────────────────────────────────────────
    // IO
    // ─────────────────────────────────────────────────────────────

    static string GetLogDir()
    {
        string dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "TrainingLogs"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    static string GetBrainsDir()
    {
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..",
                                             "Assets", "Prefabs", "ArturoBrains"));
    }

    static string SanitizeFileName(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars())
            s = s.Replace(c, '_');
        return s;
    }

    static Brain TryLoadBrain(string fileName)
    {
        string path = Path.Combine(GetBrainsDir(), fileName);
        if (!File.Exists(path)) return null;

        var options = new JsonSerializerOptions { IncludeFields = true };
        BrainData data = JsonSerializer.Deserialize<BrainData>(File.ReadAllText(path), options);
        return Brain.FromData(data);
    }

    // Serializa BrainData en el mismo formato JSON que produce JsonUtility,
    // para que el archivo sea cargable directamente por ArturoAI en Unity.
    static void SaveChampionJson(Brain brain, ValidationStats stats)
    {
        BrainData d = brain.ToData();
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append('{');
        sb.Append("\"numInputs\":").Append(d.numInputs).Append(',');
        sb.Append("\"numHidden\":").Append(d.numHidden).Append(',');
        sb.Append("\"numOutputs\":").Append(d.numOutputs).Append(',');
        AppendFloatArray(sb, "flattenedInputHidden", d.flattenedInputHidden, ci); sb.Append(',');
        AppendFloatArray(sb, "flattenedHiddenOutput", d.flattenedHiddenOutput, ci); sb.Append(',');
        AppendFloatArray(sb, "flattenedBiasHidden", d.flattenedBiasHidden, ci); sb.Append(',');
        AppendFloatArray(sb, "flattenedBiasOutput", d.flattenedBiasOutput, ci); sb.Append(',');
        sb.Append("\"lineageId\":").Append(d.lineageId).Append(',');
        sb.Append("\"parentLineageId\":").Append(d.parentLineageId);
        sb.Append('}');

        string dir = GetBrainsDir();
        Directory.CreateDirectory(dir);
        int wr = (int)Math.Round(stats.WinRate * 100);
        int eff = (int)Math.Round(stats.MedianEfficiency * 100);
        string path = Path.Combine(dir, $"arturo_v2_wr{wr}_eff{eff}.json");
        File.WriteAllText(path, sb.ToString());
        Console.WriteLine($"\nCerebro campeon v2 guardado (formato JsonUtility): {path}");
    }

    static void AppendFloatArray(StringBuilder sb, string name, float[] arr, CultureInfo ci)
    {
        sb.Append('"').Append(name).Append("\":[");
        for (int i = 0; i < arr.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(arr[i].ToString("R", ci));
        }
        sb.Append(']');
    }
}
