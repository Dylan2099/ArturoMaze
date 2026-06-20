// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

// Configuracion del entrenamiento evolutivo. Valores por defecto razonables
// para laberintos 21x21 (los del juego).
public class EvolutionConfig
{
    public int PopulationSize = 150;
    public int EliteCount = 5;            // copias exactas del top que sobreviven
    public float ParentFraction = 0.2f;   // fraccion superior elegible como padre
    public float MutationRate = 0.1f;     // probabilidad de mutar cada peso
    public float SigmaFine = 0.1f;        // mutacion fina (refinamiento)
    public float SigmaWild = 0.5f;        // mutacion agresiva (exploracion)
    public float WildFraction = 0.2f;     // fraccion de descendencia con mutacion agresiva

    public int MazeWidth = 21;
    public int MazeHeight = 21;
    public int MazesPerGeneration = 4;    // K laberintos NUEVOS por generacion (anti-memorizacion)
    public float StepBudgetFactor = 2f;   // presupuesto de pasos = W * H * factor

    public int MasterSeed = 12345;        // semilla maestra: todo el run es reproducible

    // Conjunto de validacion held-out: semillas reservadas que JAMAS se usan
    // en entrenamiento. Medir aqui es la unica forma honesta de saber si el
    // cerebro generaliza o solo memoriza.
    public int ValidationMazes = 30;
    public int ValidationSeedBase = 1_000_000;
}

public struct GenerationStats
{
    public int Generation;
    public float BestFitness;     // media sobre los K laberintos del mejor individuo
    public float MeanFitness;     // media poblacional
    public float BestWinRate;     // % de los K laberintos ganados por el mejor individuo
    public float PopWinRate;      // % de episodios (individuo x laberinto) ganados
    public float PopKeyRate;      // % de episodios con llave conseguida
}

public struct ValidationStats
{
    public int Generation;
    public float WinRate;
    public float KeyRate;
    public float MeanScore;
    public float MedianEfficiency; // mediana de (optimo/pasos) sobre los episodios ganados

    // Orden de seleccion del campeon: primero IGUALAR a A* en exito (win rate),
    // despues acercarse a A* en camino (eficiencia mediana, robusta a outliers),
    // y como ultimo desempate el score medio.
    public bool BetterThan(ValidationStats other)
    {
        if (WinRate != other.WinRate) return WinRate > other.WinRate;
        if (MedianEfficiency != other.MedianEfficiency) return MedianEfficiency > other.MedianEfficiency;
        return MeanScore > other.MeanScore;
    }
}

// C# PURO: algoritmo genetico determinista y testeable.
// Decisiones de diseno (y su porque):
//   - Cada generacion se evalua en K laberintos NUEVOS, los mismos K para toda
//     la poblacion (common random numbers: la comparacion entre individuos es
//     justa y con menos varianza). Entrenar siempre en el mismo laberinto
//     -como ocurre al entrenar en un solo laberinto fijo- selecciona memorizadores, no solucionadores.
//   - El fitness de un individuo es la MEDIA de su puntuacion en los K laberintos.
//   - Validacion periodica en un conjunto held-out fijo y disjunto; el "campeon"
//     que se guarda es el mejor segun validacion, nunca segun fitness de
//     entrenamiento (evita seleccionar individuos con suerte).
public class EvolutionEngine
{
    public readonly EvolutionConfig Config;
    public int Generation { get; private set; }

    public Brain BestOfLastGeneration { get; private set; }
    public GenerationStats LastStats { get; private set; }

    public Brain Champion { get; private set; }
    public ValidationStats ChampionStats { get; private set; }
    public bool HasChampion { get; private set; }

    readonly Random rng;
    readonly List<Brain> population = new List<Brain>();
    readonly SimMaze[] validationSet;

    // seedBrains (opcional): cerebros campeones de una etapa anterior. Si se
    // proporcionan, la poblacion inicial NO es aleatoria: clones exactos de cada
    // semilla + descendencia con mutacion fina. Es el mecanismo de fine-tune
    // ("mutar cerebros ya entrenados hasta que sean eficientes").
    public EvolutionEngine(EvolutionConfig config, IReadOnlyList<Brain> seedBrains = null)
    {
        Config = config;
        rng = new Random(config.MasterSeed);

        if (seedBrains != null && seedBrains.Count > 0)
        {
            foreach (Brain seed in seedBrains)
                if (population.Count < config.PopulationSize)
                    population.Add(seed.Clone());

            while (population.Count < config.PopulationSize)
            {
                Brain child = seedBrains[rng.Next(seedBrains.Count)].Clone();
                child.Mutate(config.MutationRate, config.SigmaFine, rng);
                population.Add(child);
            }
        }
        else
        {
            for (int i = 0; i < config.PopulationSize; i++)
                population.Add(new Brain(rng));
        }

        validationSet = new SimMaze[config.ValidationMazes];
        for (int i = 0; i < config.ValidationMazes; i++)
            validationSet[i] = new SimMaze(config.MazeWidth, config.MazeHeight, config.ValidationSeedBase + i);
    }

    int StepBudget => (int)(Config.MazeWidth * Config.MazeHeight * Config.StepBudgetFactor);

    public GenerationStats RunGeneration()
    {
        Generation++;

        // K laberintos frescos para esta generacion (semillas fuera del rango de validacion)
        SimMaze[] mazes = new SimMaze[Config.MazesPerGeneration];
        for (int k = 0; k < mazes.Length; k++)
            mazes[k] = new SimMaze(Config.MazeWidth, Config.MazeHeight, rng.Next(0, Config.ValidationSeedBase));

        int n = population.Count;
        float[] fitness = new float[n];
        int[] winsPerIndividual = new int[n];
        int totalWins = 0, totalKeys = 0;

        for (int i = 0; i < n; i++)
        {
            float sum = 0f;
            for (int k = 0; k < mazes.Length; k++)
            {
                EpisodeResult r = MazeEpisode.RunBrain(mazes[k], population[i], StepBudget);
                sum += r.Score;
                if (r.Won) { winsPerIndividual[i]++; totalWins++; }
                if (r.GotKey) totalKeys++;
            }
            fitness[i] = sum / mazes.Length;
        }

        // Orden descendente por fitness
        int[] order = new int[n];
        for (int i = 0; i < n; i++) order[i] = i;
        Array.Sort(order, (a, b) => fitness[b].CompareTo(fitness[a]));

        float meanFit = 0f;
        for (int i = 0; i < n; i++) meanFit += fitness[i];
        meanFit /= n;

        int bestIdx = order[0];
        BestOfLastGeneration = population[bestIdx].Clone();

        LastStats = new GenerationStats
        {
            Generation = Generation,
            BestFitness = fitness[bestIdx],
            MeanFitness = meanFit,
            BestWinRate = (float)winsPerIndividual[bestIdx] / mazes.Length,
            PopWinRate = (float)totalWins / (n * mazes.Length),
            PopKeyRate = (float)totalKeys / (n * mazes.Length)
        };

        Reproduce(fitness, order);
        return LastStats;
    }

    void Reproduce(float[] fitness, int[] order)
    {
        int n = Config.PopulationSize;
        List<Brain> next = new List<Brain>(n);

        // Elitismo: el top sobrevive intacto
        for (int i = 0; i < Config.EliteCount && i < n; i++)
            next.Add(population[order[i]].Clone());

        int parentPool = Math.Max(2, (int)(n * Config.ParentFraction));
        int wildCount = (int)((n - next.Count) * Config.WildFraction);

        while (next.Count < n)
        {
            Brain parent = population[order[rng.Next(parentPool)]];
            Brain child = parent.Clone();

            bool wild = (n - next.Count) <= wildCount;
            child.Mutate(Config.MutationRate, wild ? Config.SigmaWild : Config.SigmaFine, rng);
            next.Add(child);
        }

        population.Clear();
        population.AddRange(next);
    }

    // Evalua un cerebro en el conjunto held-out completo.
    public ValidationStats Validate(Brain brain)
    {
        int wins = 0, keys = 0;
        float scoreSum = 0f;
        List<float> efficiencies = new List<float>();

        foreach (SimMaze maze in validationSet)
        {
            EpisodeResult r = MazeEpisode.RunBrain(maze, brain, StepBudget);
            if (r.Won) { wins++; efficiencies.Add(r.Efficiency); }
            if (r.GotKey) keys++;
            scoreSum += r.Score;
        }

        return new ValidationStats
        {
            Generation = Generation,
            WinRate = (float)wins / validationSet.Length,
            KeyRate = (float)keys / validationSet.Length,
            MeanScore = scoreSum / validationSet.Length,
            MedianEfficiency = Median(efficiencies)
        };
    }

    public static float Median(List<float> values)
    {
        if (values.Count == 0) return 0f;
        values.Sort();
        int mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) * 0.5f;
    }

    // Valida al mejor de la ultima generacion y actualiza el campeon global
    // si lo supera EN VALIDACION. Devuelve las stats medidas.
    public ValidationStats ValidateBestAndUpdateChampion()
    {
        return ConsiderChampion(BestOfLastGeneration);
    }

    // Valida un cerebro arbitrario (p. ej. el campeon de una etapa anterior)
    // y lo adopta como campeon si supera al actual en este conjunto held-out.
    public ValidationStats ConsiderChampion(Brain candidate)
    {
        ValidationStats stats = Validate(candidate);
        if (!HasChampion || stats.BetterThan(ChampionStats))
        {
            Champion = candidate.Clone();
            ChampionStats = stats;
            HasChampion = true;
        }
        return stats;
    }

    // ── Logging CSV ──

    public static string CsvHeader =>
        "generation,best_fitness,mean_fitness,best_train_winrate,pop_winrate,pop_keyrate,val_winrate,val_keyrate,val_score,val_median_eff";

    public static string CsvLine(GenerationStats g, ValidationStats? v = null)
    {
        var ci = CultureInfo.InvariantCulture;
        StringBuilder sb = new StringBuilder();
        sb.Append(g.Generation).Append(',');
        sb.Append(g.BestFitness.ToString("F4", ci)).Append(',');
        sb.Append(g.MeanFitness.ToString("F4", ci)).Append(',');
        sb.Append(g.BestWinRate.ToString("F3", ci)).Append(',');
        sb.Append(g.PopWinRate.ToString("F3", ci)).Append(',');
        sb.Append(g.PopKeyRate.ToString("F3", ci)).Append(',');
        if (v.HasValue)
        {
            sb.Append(v.Value.WinRate.ToString("F3", ci)).Append(',');
            sb.Append(v.Value.KeyRate.ToString("F3", ci)).Append(',');
            sb.Append(v.Value.MeanScore.ToString("F4", ci)).Append(',');
            sb.Append(v.Value.MedianEfficiency.ToString("F4", ci));
        }
        else
        {
            sb.Append(",,,");
        }
        return sb.ToString();
    }
}
