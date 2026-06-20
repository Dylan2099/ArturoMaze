// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Entrenador headless: ejecuta el EvolutionEngine (C# puro, sin fisicas ni
// tiempo real) dentro de Unity, repartiendo generaciones entre frames.
//
// Ventajas frente al entrenamiento visual con agentes fisicos en escena:
//   - Ordenes de magnitud mas rapido (cientos de episodios por segundo vs
//     20 segundos de reloj por generacion).
//   - Determinista: misma semilla maestra => mismo resultado, bit a bit.
//   - Evalua cada cerebro en K laberintos nuevos por generacion y mide la
//     generalizacion en un conjunto held-out: el cerebro guardado es el mejor
//     EN VALIDACION, con una metrica honesta (% de laberintos nunca vistos
//     que resuelve).
//
// Uso: anadir este componente a un GameObject vacio en una escena (no hace
// falta laberinto en escena) y pulsar Play. Progreso en consola, log CSV en
// TrainingLogs/ y cerebros en Assets/Prefabs/ArturoBrains/.
public class HeadlessTrainer : MonoBehaviour
{
    [Header("Evolucion")]
    public int populationSize = 150;
    public int mazesPerGeneration = 4;
    public int mazeWidth = 21;
    public int mazeHeight = 21;
    public float mutationRate = 0.1f;
    public int masterSeed = 12345;

    [Header("Parada y validacion")]
    public int maxGenerations = 3000;
    public int validateEvery = 25;
    public int validationMazes = 30;
    [Range(0f, 1f)] public float targetValidationWinRate = 0.95f;

    [Header("Rendimiento")]
    [Tooltip("Milisegundos de CPU por frame dedicados a entrenar")]
    public int frameBudgetMs = 50;

    [Header("Estado (solo lectura)")]
    public int currentGeneration = 0;
    public float lastBestFitness = 0f;
    public float lastValidationWinRate = 0f;
    public float championValidationWinRate = 0f;

    EvolutionEngine engine;
    readonly List<string> csvLines = new List<string>();
    string csvPath;
    int savedVersion = 1;

    void Start()
    {
        var config = new EvolutionConfig
        {
            PopulationSize = populationSize,
            MazesPerGeneration = mazesPerGeneration,
            MazeWidth = mazeWidth,
            MazeHeight = mazeHeight,
            MutationRate = mutationRate,
            MasterSeed = masterSeed,
            ValidationMazes = validationMazes
        };
        engine = new EvolutionEngine(config);

        string logDir = Path.Combine(Application.dataPath, "../TrainingLogs");
        Directory.CreateDirectory(logDir);
        csvPath = Path.Combine(logDir, $"train_seed{masterSeed}_{System.DateTime.Now:yyyyMMdd_HHmmss}.csv");
        csvLines.Add(EvolutionEngine.CsvHeader);

        Debug.Log($"<color=cyan>[HeadlessTrainer] Inicio. Pop={populationSize}, K={mazesPerGeneration} laberintos/gen, " +
                  $"validacion={validationMazes} laberintos held-out, seed={masterSeed}.</color>");

        StartCoroutine(TrainLoop());
    }

    IEnumerator TrainLoop()
    {
        var sw = new System.Diagnostics.Stopwatch();

        while (currentGeneration < maxGenerations)
        {
            sw.Restart();

            while (sw.ElapsedMilliseconds < frameBudgetMs && currentGeneration < maxGenerations)
            {
                GenerationStats g = engine.RunGeneration();
                currentGeneration = g.Generation;
                lastBestFitness = g.BestFitness;

                bool validateNow = g.Generation % validateEvery == 0;
                ValidationStats? v = null;

                if (validateNow)
                {
                    ValidationStats stats = engine.ValidateBestAndUpdateChampion();
                    v = stats;
                    lastValidationWinRate = stats.WinRate;
                    championValidationWinRate = engine.ChampionStats.WinRate;

                    Debug.Log($"[HeadlessTrainer] Gen {g.Generation} | fit mejor {g.BestFitness:F3} | " +
                              $"media {g.MeanFitness:F3} | win pop {g.PopWinRate:P0} | " +
                              $"<b>validacion: {stats.WinRate:P0} win, {stats.KeyRate:P0} llave</b>");

                    // ChampionStats.Generation == generacion actual -> el campeon se renovo ahora
                    if (engine.HasChampion && engine.ChampionStats.Generation == g.Generation)
                        SaveChampion();
                }

                csvLines.Add(EvolutionEngine.CsvLine(g, v));

                if (engine.HasChampion && engine.ChampionStats.WinRate >= targetValidationWinRate)
                {
                    FinishTraining($"objetivo alcanzado: {engine.ChampionStats.WinRate:P0} en validacion");
                    yield break;
                }
            }

            FlushCsv();
            yield return null;
        }

        FinishTraining("maximo de generaciones alcanzado");
    }

    void FinishTraining(string reason)
    {
        FlushCsv();
        if (engine.HasChampion)
        {
            SaveChampion();
            Debug.Log($"<color=green>[HeadlessTrainer] Fin ({reason}). Campeon: " +
                      $"{engine.ChampionStats.WinRate:P0} de {validationMazes} laberintos held-out resueltos " +
                      $"(gen {engine.ChampionStats.Generation}). Log: {csvPath}</color>");
        }
        else
        {
            Debug.LogWarning($"[HeadlessTrainer] Fin ({reason}) sin campeon validado. Log: {csvPath}");
        }
    }

    void SaveChampion()
    {
        string json = BrainSerializer.ToJson(engine.Champion);
        PlayerPrefs.SetString("ArturoBrainMaster", json);
        PlayerPrefs.Save();

#if UNITY_EDITOR
        string folderPath = Path.Combine(Application.dataPath, "Prefabs/ArturoBrains");
        Directory.CreateDirectory(folderPath);

        string fileName = $"arturo_evo_v{savedVersion}_wr{Mathf.RoundToInt(engine.ChampionStats.WinRate * 100)}.json";
        File.WriteAllText(Path.Combine(folderPath, fileName), json);
        File.WriteAllText(Path.Combine(folderPath, "arturo_master.json"), json);
        UnityEditor.AssetDatabase.Refresh();

        Debug.Log($"<color=green>[HeadlessTrainer] Guardado {fileName} " +
                  $"(validacion: {engine.ChampionStats.WinRate:P0} win).</color>");
        savedVersion++;
#endif
    }

    void FlushCsv()
    {
        if (csvLines.Count == 0) return;
        File.AppendAllLines(csvPath, csvLines);
        csvLines.Clear();
    }

    void OnDestroy()
    {
        FlushCsv();
    }
}
