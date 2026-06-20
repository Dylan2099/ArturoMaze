// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using System.Collections.Generic;

// C# PURO: entorno de laberinto para entrenamiento headless.
// Replica la semantica del mundo Unity (MazeSpawner3D):
//   - laberinto DFS generado por MazeGeneratorLogic (con semilla -> reproducible)
//   - inicio en (1,1), salida en (Width-2, Height-2)
//   - llave en una celda libre aleatoria (misma regla que el spawner)
// Ademas precalcula mapas de distancia BFS (distancia REAL en el laberinto,
// no euclidiana), que son la base de un fitness no-enganoso y de los tests
// con politica oraculo.
public class SimMaze
{
    public readonly int Width;
    public readonly int Height;
    public readonly int Seed;
    public readonly int[,] Grid; // 1 = pared, 0 = camino

    public readonly int StartX, StartY;
    public readonly int ExitX, ExitY;
    public readonly int KeyX, KeyY;

    // Distancia BFS (en celdas) desde cada celda hasta la llave / salida.
    // -1 = inalcanzable o pared.
    public readonly int[,] DistToKey;
    public readonly int[,] DistToExit;

    public SimMaze(int width, int height, int seed)
    {
        Width = width;
        Height = height;
        Seed = seed;

        MazeGeneratorLogic logic = new MazeGeneratorLogic(width, height);
        logic.GenerateMaze(1, 1, seed);
        Grid = logic.Grid;

        StartX = 1; StartY = 1;
        ExitX = width - 2; ExitY = height - 2;

        // Colocacion de llave: celda libre aleatoria (regla identica al spawner,
        // que elige entre todos los caminos). RNG derivado del seed para
        // que el escenario completo sea reproducible.
        List<int> freeCells = new List<int>();
        for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
                if (Grid[x, y] == 0)
                    freeCells.Add(x * height + y);

        Random placementRng = new Random(unchecked(seed * 486187739 + 1));
        int chosen = freeCells[placementRng.Next(freeCells.Count)];
        KeyX = chosen / height;
        KeyY = chosen % height;

        DistToKey = Bfs(KeyX, KeyY);
        DistToExit = Bfs(ExitX, ExitY);
    }

    public bool IsWall(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height) return true;
        return Grid[x, y] == 1;
    }

    // BFS clasico en 4-vecindad sobre celdas de camino.
    public int[,] Bfs(int fromX, int fromY)
    {
        int[,] dist = new int[Width, Height];
        for (int x = 0; x < Width; x++)
            for (int y = 0; y < Height; y++)
                dist[x, y] = -1;

        if (IsWall(fromX, fromY)) return dist;

        Queue<(int x, int y)> queue = new Queue<(int, int)>();
        dist[fromX, fromY] = 0;
        queue.Enqueue((fromX, fromY));

        int[] dx = { 0, 0, -1, 1 };
        int[] dy = { 1, -1, 0, 0 };

        while (queue.Count > 0)
        {
            var (cx, cy) = queue.Dequeue();
            for (int i = 0; i < 4; i++)
            {
                int nx = cx + dx[i];
                int ny = cy + dy[i];
                if (!IsWall(nx, ny) && dist[nx, ny] == -1)
                {
                    dist[nx, ny] = dist[cx, cy] + 1;
                    queue.Enqueue((nx, ny));
                }
            }
        }
        return dist;
    }

    // Raycast sobre la rejilla mediante DDA. Devuelve la distancia (en unidades
    // de mundo, 1 celda = 1 unidad) desde el CENTRO de la celda (sx,sy) hasta
    // la cara de la primera celda-pared, igual que Physics.Raycast contra los
    // cubos de pared en Unity (un muro a k celdas devuelve k - 0.5).
    // Si no hay impacto dentro de maxDist devuelve maxDist.
    // Convencion de esquinas: cuando el rayo diagonal pasa exactamente por una
    // esquina, se considera impacto si cualquiera de las dos celdas adyacentes
    // a la esquina es pared (sensado conservador y determinista).
    public float RayDistance(int sx, int sy, float dirX, float dirY, float maxDist = 20f)
    {
        double dx = dirX, dy = dirY;
        double len = Math.Sqrt(dx * dx + dy * dy);
        dx /= len; dy /= len;

        int stepX = dx > 1e-9 ? 1 : (dx < -1e-9 ? -1 : 0);
        int stepY = dy > 1e-9 ? 1 : (dy < -1e-9 ? -1 : 0);

        double tMaxX = stepX != 0 ? 0.5 / Math.Abs(dx) : double.PositiveInfinity;
        double tMaxY = stepY != 0 ? 0.5 / Math.Abs(dy) : double.PositiveInfinity;
        double tDeltaX = stepX != 0 ? 1.0 / Math.Abs(dx) : double.PositiveInfinity;
        double tDeltaY = stepY != 0 ? 1.0 / Math.Abs(dy) : double.PositiveInfinity;

        int x = sx, y = sy;
        const double eps = 1e-9;

        while (true)
        {
            double t;
            if (Math.Abs(tMaxX - tMaxY) < eps && stepX != 0 && stepY != 0)
            {
                // Cruce exacto de esquina
                t = tMaxX;
                if (t > maxDist) return maxDist;
                if (IsWall(x + stepX, y) || IsWall(x, y + stepY))
                    return (float)t;
                x += stepX; y += stepY;
                tMaxX += tDeltaX; tMaxY += tDeltaY;
            }
            else if (tMaxX < tMaxY)
            {
                t = tMaxX;
                if (t > maxDist) return maxDist;
                x += stepX;
                tMaxX += tDeltaX;
            }
            else
            {
                t = tMaxY;
                if (t > maxDist) return maxDist;
                y += stepY;
                tMaxY += tDeltaY;
            }

            if (IsWall(x, y)) return (float)t;
        }
    }
}
