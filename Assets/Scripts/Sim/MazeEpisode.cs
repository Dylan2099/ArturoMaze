// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using System.Collections.Generic;

// Resultado de un episodio completo de simulacion.
public struct EpisodeResult
{
    public bool Won;
    public bool GotKey;
    public int Steps;          // celdas recorridas
    public int Decisions;      // decisiones de la red
    public int FinalX, FinalY;
    public int UniqueCells;
    public float Score;        // fitness del episodio, ver MazeEpisode.ScoreOf

    // Metricas de eficiencia y bucles (benchmark / fitness):
    public int OptimalSteps;     // camino optimo BFS start->llave->salida
    public int MaxVisits;        // visitas a la celda mas pisada (bucle = alto)
    public int BacktrackWithKey; // pasos CON llave que alejan (BFS) de la salida

    // optimo/real en [0,1]; 0 si no gano.
    public float Efficiency => Won && Steps > 0 ? Math.Min(1f, (float)OptimalSteps / Steps) : 0f;
}

// C# PURO: simula un episodio del agente en la rejilla, replicando las reglas
// de decision y movimiento de ArturoAI en Unity:
//   - 16 entradas: 8 raycasts (4 cardinales + 4 diagonales), brujula (/1.5),
//     visitas a la celda actual, flag de llave y visitas de las 4 celdas vecinas.
//   - action masking: nunca elegir direccion con pared; prohibido volver a la
//     celda anterior salvo que sea la unica opcion o tras recoger la llave.
//   - movimiento "slide": avanza en linea recta hasta pared o abertura lateral.
//   - al pisar la llave: hasKey=true y el objetivo pasa a ser la salida.
//   - al pisar la salida CON llave: victoria.
//
// Codificacion de visitas (entradas 10 y 12-15):
//   - Nueva (por defecto): 1 - 1/(1+v). Sin saturacion: distingue 1 vs 5 vs 20
//     visitas, condicion necesaria para que la regla de Tremaux aprendida no se
//     "ciegue" dentro de un bucle (el fallo observado en juego).
//   - Legacy (clamp(v/4)): solo para evaluar cerebros antiguos en benchmark.
public class MazeEpisode
{
    public readonly SimMaze Maze;
    public readonly int StepBudget;
    public readonly bool LegacyVisitEncoding;

    public int X, Y;
    public bool HasKey;
    public bool Won;
    public int Steps;
    public int Decisions;
    public int MaxVisits;
    public int BacktrackWithKey;

    int prevCellX, prevCellY;
    bool forzarLibertadMovimiento;

    readonly Dictionary<(int, int), int> visits = new Dictionary<(int, int), int>();
    readonly HashSet<(int, int)> visited = new HashSet<(int, int)>();

    // Acciones: 0 = +Y (forward/+z en Unity), 1 = -Y (back), 2 = -X (left), 3 = +X (right)
    static readonly int[] DirX = { 0, 0, -1, 1 };
    static readonly int[] DirY = { 1, -1, 0, 0 };

    public MazeEpisode(SimMaze maze, int stepBudget, bool legacyVisitEncoding = false)
    {
        Maze = maze;
        StepBudget = stepBudget;
        LegacyVisitEncoding = legacyVisitEncoding;
        X = maze.StartX;
        Y = maze.StartY;
        prevCellX = X; prevCellY = Y; // igual que ArturoAI: posicionAnterior = celda propia al inicio
        visited.Add((X, Y));

        // Caso borde con paridad Unity: la llave puede caer en la celda de inicio
        // (el spawner elige cualquier celda libre); el trigger se dispararia al nacer.
        TryPickupOrWin();
    }

    public bool Finished => Won || Steps >= StepBudget;

    int TargetX => HasKey ? Maze.ExitX : Maze.KeyX;
    int TargetY => HasKey ? Maze.ExitY : Maze.KeyY;

    // Camino optimo offline (referencia A*): start->llave + llave->salida.
    public int OptimalSteps
    {
        get
        {
            int a = Maze.DistToKey[Maze.StartX, Maze.StartY];
            int b = Maze.DistToExit[Maze.KeyX, Maze.KeyY];
            return (a < 0 || b < 0) ? -1 : a + b;
        }
    }

    public int RawVisits(int x, int y)
    {
        visits.TryGetValue((x, y), out int v);
        return v;
    }

    float EncodeVisits(int v)
    {
        if (LegacyVisitEncoding)
            return Math.Min(1f, v / 4f);
        return 1f - 1f / (1f + v);
    }

    void TryPickupOrWin()
    {
        if (!HasKey && X == Maze.KeyX && Y == Maze.KeyY)
        {
            HasKey = true;
            forzarLibertadMovimiento = true;
        }
        if (HasKey && X == Maze.ExitX && Y == Maze.ExitY)
            Won = true;
    }

    // Vector de entradas identico (en semantica) al de ArturoAI.ThinkAndMove.
    public float[] BuildInputs()
    {
        float[] inputs = new float[16];

        inputs[0] = Maze.RayDistance(X, Y, 0f, 1f) / 20f;   // forward (+z)
        inputs[1] = Maze.RayDistance(X, Y, 0f, -1f) / 20f;  // back
        inputs[2] = Maze.RayDistance(X, Y, -1f, 0f) / 20f;  // left
        inputs[3] = Maze.RayDistance(X, Y, 1f, 0f) / 20f;   // right
        inputs[4] = Maze.RayDistance(X, Y, 1f, 1f) / 20f;   // forward+right
        inputs[5] = Maze.RayDistance(X, Y, -1f, 1f) / 20f;  // forward+left
        inputs[6] = Maze.RayDistance(X, Y, 1f, -1f) / 20f;  // back+right
        inputs[7] = Maze.RayDistance(X, Y, -1f, -1f) / 20f; // back+left

        float dx = TargetX - X;
        float dy = TargetY - Y;
        float mag = (float)Math.Sqrt(dx * dx + dy * dy);
        if (mag > 1e-6f) { dx /= mag; dy /= mag; }
        inputs[8] = dx / 1.5f;
        inputs[9] = dy / 1.5f;

        inputs[10] = EncodeVisits(RawVisits(X, Y));
        inputs[11] = HasKey ? 1f : 0f;

        // Entradas 12-15: visitas de las 4 celdas vecinas (forward/back/left/right).
        // Permiten a la red implementar la regla de Tremaux ("ve a la celda
        // menos pisada"), suficiente para resolver cualquier laberinto perfecto.
        for (int a = 0; a < 4; a++)
            inputs[12 + a] = EncodeVisits(RawVisits(X + DirX[a], Y + DirY[a]));

        return inputs;
    }

    // Mascara de acciones validas: replica exacta del action masking de ArturoAI.
    public bool[] ValidActions()
    {
        bool[] free = new bool[4];
        int opciones = 0;
        for (int a = 0; a < 4; a++)
        {
            free[a] = !Maze.IsWall(X + DirX[a], Y + DirY[a]);
            if (free[a]) opciones++;
        }

        bool evitarRegreso = opciones > 1 && !forzarLibertadMovimiento;
        bool[] valid = new bool[4];
        for (int a = 0; a < 4; a++)
        {
            valid[a] = free[a];
            if (evitarRegreso && X + DirX[a] == prevCellX && Y + DirY[a] == prevCellY)
                valid[a] = false;
        }
        return valid;
    }

    // Ejecuta una accion (debe ser valida) con la mecanica "slide":
    // avanza hasta pared de frente o abertura lateral, igual que ArturoAI.Slide.
    public void StepAction(int action)
    {
        Decisions++;

        // Paridad con ArturoAI.ThinkAndMove: el flag se consume en la decision
        // que lo usa, ANTES de que el movimiento pueda volver a activarlo
        // (la recogida de llave ocurre durante el slide posterior).
        forzarLibertadMovimiento = false;

        int dx = DirX[action], dy = DirY[action];

        while (!Finished)
        {
            if (Maze.IsWall(X + dx, Y + dy)) break;

            bool hadKeyBefore = HasKey;
            int distBefore = hadKeyBefore ? Maze.DistToExit[X, Y] : 0;

            X += dx; Y += dy;
            Steps++;
            visited.Add((X, Y));
            int v = RawVisits(X, Y) + 1;
            visits[(X, Y)] = v;
            if (v > MaxVisits) MaxVisits = v;

            // Metrica de "vagar con llave": cada paso que ALEJA (en distancia BFS
            // real) de la salida teniendo ya la llave.
            if (hadKeyBefore && Maze.DistToExit[X, Y] > distBefore)
                BacktrackWithKey++;

            TryPickupOrWin();
            if (Won) break;

            // Paramos en aberturas laterales (decision en cruces), igual que Slide()
            int lx = -dy, ly = dx;   // perpendicular izquierda
            int rx = dy, ry = -dx;   // perpendicular derecha
            bool wallLeft = Maze.IsWall(X + lx, Y + ly);
            bool wallRight = Maze.IsWall(X + rx, Y + ry);
            if (!wallLeft || !wallRight) break;
        }

        prevCellX = X - dx;
        prevCellY = Y - dy;
    }

    public EpisodeResult ToResult()
    {
        return new EpisodeResult
        {
            Won = Won,
            GotKey = HasKey,
            Steps = Steps,
            Decisions = Decisions,
            FinalX = X,
            FinalY = Y,
            UniqueCells = visited.Count,
            Score = ScoreOf(this),
            OptimalSteps = OptimalSteps,
            MaxVisits = MaxVisits,
            BacktrackWithKey = BacktrackWithKey
        };
    }

    // ── FITNESS ──
    // Puntuacion en [0, 3], monotona con el objetivo real del juego:
    //   [0,1): progreso geodesico (BFS, no euclidiano) hacia la llave.
    //   [1,2): llave conseguida + progreso geodesico hacia la salida.
    //   [2,3]: victoria + EFICIENCIA (optimo/pasos).
    // Propiedades clave:
    //   - CUALQUIER victoria puntua mas que cualquier no-victoria, y cualquier
    //     "tengo llave" mas que cualquier "sin llave".
    //   - Dentro de las victorias manda la eficiencia: ganar con el camino
    //     optimo puntua 3.0; ganar dando vueltas puntua apenas sobre 2.0.
    //     (Antes era un bonus de rapidez relativo al presupuesto, demasiado
    //     plano para presionar hacia el camino corto.)
    //   - El progreso usa distancia BFS real: acercarse en linea recta a traves
    //     de una pared NO puntua.
    public static float ScoreOf(MazeEpisode ep)
    {
        SimMaze m = ep.Maze;

        if (ep.Won)
        {
            int optimal = ep.OptimalSteps;
            if (optimal <= 0 || ep.Steps <= 0) return 3f; // llave en el inicio y salida adyacente
            return 2f + Clamp01((float)optimal / ep.Steps);
        }

        if (ep.HasKey)
        {
            int dFromKey = m.DistToExit[m.KeyX, m.KeyY];
            int dNow = m.DistToExit[ep.X, ep.Y];
            if (dFromKey <= 0 || dNow < 0) return 1f;
            return 1f + Clamp01(1f - (float)dNow / dFromKey);
        }

        int dStart = m.DistToKey[m.StartX, m.StartY];
        int dFinal = m.DistToKey[ep.X, ep.Y];
        if (dStart <= 0 || dFinal < 0) return 0f;
        return Clamp01(1f - (float)dFinal / dStart);
    }

    static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);

    // Numero de visitas a la celda actual a partir del cual se considera que la
    // politica esta en bucle y se activa el rescate Tremaux determinista.
    public const int RescueVisitThreshold = 4;

    // Ejecuta un episodio completo con un cerebro: la misma logica
    // (mascara + argmax) que usa ArturoAI en Unity.
    //
    // useRescue: garantia anti-bucle. Si la celda actual ya fue pisada >= umbral,
    // la accion pasa a ser Tremaux exacto (vecino valido con MENOS visitas raw,
    // desempate por salida de la red). Esto hace la politica COMPLETA: con
    // presupuesto suficiente siempre encuentra llave y salida, igualando a A*
    // en tasa de exito. En condiciones normales decide la red sola.
    public static EpisodeResult RunBrain(SimMaze maze, Brain brain, int stepBudget,
                                         bool legacyEncoding = false, bool useRescue = true)
    {
        MazeEpisode ep = new MazeEpisode(maze, stepBudget, legacyEncoding);

        while (!ep.Finished)
        {
            float[] outputs = brain.Think(ep.BuildInputs());
            bool[] valid = ep.ValidActions();

            int action = ChooseAction(ep, outputs, valid, useRescue);
            if (action < 0) break; // imposible en un laberinto valido; cinturon de seguridad
            ep.StepAction(action);
        }

        return ep.ToResult();
    }

    public static int ChooseAction(MazeEpisode ep, float[] outputs, bool[] valid, bool useRescue)
    {
        bool inLoop = useRescue && ep.RawVisits(ep.X, ep.Y) >= RescueVisitThreshold;

        int action = -1;
        if (inLoop)
        {
            int bestVisits = int.MaxValue;
            float bestOut = float.NegativeInfinity;
            for (int a = 0; a < 4; a++)
            {
                if (!valid[a]) continue;
                int nv = ep.RawVisits(ep.X + DirX[a], ep.Y + DirY[a]);
                if (nv < bestVisits || (nv == bestVisits && outputs[a] > bestOut))
                {
                    bestVisits = nv;
                    bestOut = outputs[a];
                    action = a;
                }
            }
        }
        else
        {
            float best = float.NegativeInfinity;
            for (int a = 0; a < 4; a++)
            {
                if (!valid[a]) continue;
                if (outputs[a] > best) { best = outputs[a]; action = a; }
            }
        }
        return action;
    }
}
