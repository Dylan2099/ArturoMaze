// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using NUnit.Framework;

// Suite de validacion cientifica del pipeline de entrenamiento.
// Estos tests responden a las preguntas que antes no tenian respuesta:
//   1. ¿El entorno es resoluble bajo las reglas que ve el agente? (oraculo BFS)
//   2. ¿El fitness ordena los comportamientos segun el objetivo real?
//   3. ¿La red es determinista y sobrevive al guardado/carga?
//   4. ¿La evolucion aprende algo medible en pocas generaciones?
public class SimTests
{
    // ─────────────────────────────────────────────────────────────
    // ENTORNO
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Laberinto_Es_Resoluble_Para_100_Semillas()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            SimMaze maze = new SimMaze(21, 21, seed);
            Assert.GreaterOrEqual(maze.DistToKey[maze.StartX, maze.StartY], 0,
                $"Seed {seed}: la llave debe ser alcanzable desde el inicio.");
            Assert.GreaterOrEqual(maze.DistToExit[maze.KeyX, maze.KeyY], 0,
                $"Seed {seed}: la salida debe ser alcanzable desde la llave.");
        }
    }

    [Test]
    public void Laberinto_Con_Semilla_Es_Reproducible()
    {
        SimMaze a = new SimMaze(21, 21, 777);
        SimMaze b = new SimMaze(21, 21, 777);

        for (int x = 0; x < 21; x++)
            for (int y = 0; y < 21; y++)
                Assert.AreEqual(a.Grid[x, y], b.Grid[x, y], $"Celda ({x},{y}) difiere con la misma semilla.");

        Assert.AreEqual(a.KeyX, b.KeyX);
        Assert.AreEqual(a.KeyY, b.KeyY);
    }

    [Test]
    public void Raycast_Cardinal_Tiene_Paridad_Con_Fisicas_Unity()
    {
        // Pared a k celdas => distancia k - 0.5 (la cara del cubo), igual que
        // Physics.Raycast contra muros de 1x1 centrados en la celda.
        SimMaze maze = new SimMaze(21, 21, 3);

        for (int seed = 0; seed < 10; seed++)
        {
            maze = new SimMaze(21, 21, seed);
            int x = maze.StartX, y = maze.StartY;

            int k = 0;
            while (!maze.IsWall(x, y + k + 1)) k++;
            float expected = k + 0.5f;
            Assert.AreEqual(expected, maze.RayDistance(x, y, 0f, 1f), 1e-4f,
                $"Seed {seed}: raycast +Y incorrecto.");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // ORACULO: demuestra que el problema ES resoluble con las reglas
    // del juego (mascara de acciones, slide, no-regreso, llave→salida).
    // Si este test pasa, cualquier fallo de aprendizaje es del algoritmo
    // de entrenamiento, no del entorno: separa las dos hipotesis.
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Oraculo_BFS_Resuelve_50_Laberintos_Con_Las_Reglas_Del_Juego()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            SimMaze maze = new SimMaze(21, 21, seed);
            int budget = 21 * 21 * 2;
            EpisodeResult r = RunOracle(maze, budget);

            Assert.IsTrue(r.Won, $"Seed {seed}: el oráculo no ganó (pasos {r.Steps}, llave {r.GotKey}).");
            Assert.LessOrEqual(r.Steps, budget);
            Assert.GreaterOrEqual(r.Score, 2f, "Toda victoria debe puntuar >= 2.");
        }
    }

    // Politica oraculo: desciende el gradiente BFS hacia el objetivo actual,
    // usando EXACTAMENTE la misma interfaz de acciones que la red neuronal.
    public static EpisodeResult RunOracle(SimMaze maze, int budget)
    {
        MazeEpisode ep = new MazeEpisode(maze, budget);
        int[] dirX = { 0, 0, -1, 1 };
        int[] dirY = { 1, -1, 0, 0 };

        while (!ep.Finished)
        {
            int[,] dist = ep.HasKey ? maze.DistToExit : maze.DistToKey;
            bool[] valid = ep.ValidActions();

            int action = -1;
            int best = int.MaxValue;
            for (int a = 0; a < 4; a++)
            {
                if (!valid[a]) continue;
                int nx = ep.X + dirX[a], ny = ep.Y + dirY[a];
                int d = dist[nx, ny];
                if (d >= 0 && d < best) { best = d; action = a; }
            }

            Assert.GreaterOrEqual(action, 0,
                $"El camino óptimo BFS quedó bloqueado por la máscara en ({ep.X},{ep.Y}): " +
                "las reglas del juego impedirían resolver este laberinto.");
            ep.StepAction(action);
        }
        return ep.ToResult();
    }

    // ─────────────────────────────────────────────────────────────
    // FITNESS: el orden importa mas que los valores absolutos
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Fitness_Victoria_Domina_A_Llave_Y_Llave_Domina_A_Progreso()
    {
        // Victoria (oraculo) >= 2; quedarse quieto sin llave < 1.
        SimMaze maze = new SimMaze(21, 21, 11);
        if (maze.KeyX == maze.StartX && maze.KeyY == maze.StartY)
            maze = new SimMaze(21, 21, 12); // evitar el caso degenerado llave-en-inicio

        EpisodeResult win = RunOracle(maze, 21 * 21 * 2);
        Assert.GreaterOrEqual(win.Score, 2f);

        MazeEpisode quieto = new MazeEpisode(maze, 21 * 21 * 2);
        float scoreQuieto = MazeEpisode.ScoreOf(quieto);
        Assert.Less(scoreQuieto, 1f, "Sin llave, la puntuación debe ser < 1.");
        Assert.AreEqual(0f, scoreQuieto, 1e-4f, "Sin moverse, el progreso debe ser 0.");
    }

    // El rescate Tremaux (activo en RunBrain y ArturoAI) hace la politica
    // COMPLETA: con presupuesto suficiente, hasta un cerebro ALEATORIO gana
    // siempre. Es la garantia que iguala a A* en tasa de exito.
    [Test]
    public void Rescate_AntiBucle_Hace_La_Politica_Completa()
    {
        Random rng = new Random(123);
        for (int i = 0; i < 10; i++)
        {
            SimMaze maze = new SimMaze(21, 21, 500 + i);
            Brain brain = new Brain(rng);
            EpisodeResult r = MazeEpisode.RunBrain(maze, brain, 21 * 21 * 12);
            Assert.IsTrue(r.Won, $"Seed {500 + i}: cerebro aleatorio + rescate debe ganar con presupuesto amplio.");
        }
    }

    [Test]
    public void Fitness_De_Eficiencia_Oraculo_Puntua_Cerca_De_3()
    {
        // El oraculo BFS sigue el camino casi optimo: su score debe rozar 3.0.
        // Garantiza que el fitness realmente discrimina eficiencia dentro de
        // las victorias (antes un bonus plano de rapidez no lo hacia).
        SimMaze maze = new SimMaze(21, 21, 11);
        EpisodeResult r = RunOracle(maze, 21 * 21 * 2);
        Assert.GreaterOrEqual(r.Score, 2.8f, $"Oraculo puntua {r.Score:F2}; el fitness no premia eficiencia.");
    }

    [Test]
    public void Episodio_Con_Cerebro_Aleatorio_Termina_Y_Respeta_Paredes()
    {
        Random rng = new Random(99);
        for (int i = 0; i < 20; i++)
        {
            SimMaze maze = new SimMaze(21, 21, 200 + i);
            Brain brain = new Brain(rng);
            int budget = 21 * 21 * 2;

            EpisodeResult r = MazeEpisode.RunBrain(maze, brain, budget);

            Assert.LessOrEqual(r.Steps, budget, "El episodio debe respetar el presupuesto de pasos.");
            Assert.IsFalse(maze.IsWall(r.FinalX, r.FinalY), "El agente nunca debe acabar dentro de una pared.");
        }
    }

    // ─────────────────────────────────────────────────────────────
    // RED NEURONAL
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Cerebro_Es_Determinista()
    {
        Brain brain = new Brain(new Random(5));
        float[] inputs = new float[16];
        Random rng = new Random(7);
        for (int i = 0; i < 16; i++) inputs[i] = (float)rng.NextDouble() * 2f - 1f;

        float[] a = brain.Think(inputs);
        float[] b = brain.Think(inputs);
        CollectionAssert.AreEqual(a, b, "Mismas entradas deben producir las mismas salidas.");
    }

    [Test]
    public void Cerebro_Sobrevive_Roundtrip_JSON()
    {
        Brain original = new Brain(new Random(8));
        Brain cargado = BrainSerializer.FromJson(BrainSerializer.ToJson(original));

        float[] inputs = new float[16];
        Random rng = new Random(9);
        for (int t = 0; t < 10; t++)
        {
            for (int i = 0; i < 16; i++) inputs[i] = (float)rng.NextDouble() * 2f - 1f;
            CollectionAssert.AreEqual(original.Think(inputs), cargado.Think(inputs),
                "El cerebro cargado debe comportarse idéntico al original.");
        }
    }

    [Test]
    public void Clon_Es_Independiente_Del_Original()
    {
        Brain original = new Brain(new Random(10));
        Brain clon = original.Clone();
        clon.Mutate(1f, 0.5f, new Random(11));

        float[] inputs = new float[16];
        for (int i = 0; i < 16; i++) inputs[i] = 0.5f;

        float[] a = original.Think(inputs);
        float[] b = clon.Think(inputs);
        CollectionAssert.AreNotEqual(a, b, "Mutar el clon no debe ser un no-op...");

        Brain referencia = new Brain(new Random(10));
        CollectionAssert.AreEqual(referencia.Think(inputs), a,
            "...y el original no debe verse afectado por mutar el clon.");
    }

    // ─────────────────────────────────────────────────────────────
    // APRENDIZAJE: smoke test de evolucion (rapido, laberintos 11x11)
    // ─────────────────────────────────────────────────────────────

    [Test]
    public void Evolucion_Mejora_El_Fitness_En_Pocas_Generaciones()
    {
        var config = new EvolutionConfig
        {
            PopulationSize = 60,
            MazeWidth = 11,
            MazeHeight = 11,
            MazesPerGeneration = 3,
            ValidationMazes = 15,
            MasterSeed = 42
        };
        var engine = new EvolutionEngine(config);

        GenerationStats first = engine.RunGeneration();
        GenerationStats last = first;
        for (int g = 0; g < 39; g++)
            last = engine.RunGeneration();

        ValidationStats val = engine.ValidateBestAndUpdateChampion();

        Assert.Greater(last.MeanFitness, first.MeanFitness,
            "El fitness medio poblacional debe mejorar tras 40 generaciones.");
        Assert.Greater(val.KeyRate, 0.3f,
            "Tras 40 generaciones en laberintos 11x11 el campeón debería conseguir la llave en >30% de laberintos nunca vistos.");
    }
}
