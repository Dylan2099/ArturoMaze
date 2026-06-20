// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

//PURE C# trabaja sin unity funciona en cualquier entorno
using System.Collections.Generic;

public class MazeGeneratorLogic
{
    //matriz bidimencional de ints, donde cada celda e sun bloque de laberinto
    public int[,] Grid;
    public int Width; // el ancho y el alto del mapa siempre deben ser números impares 
    public int Height;


    //estructura propia para almacenar coordenadas sin depender de Unity
    public struct MazeCell
    {
        public int x, y;

        //constructor de la estructura, recibe las coordenadas x e y
        public MazeCell(int x, int y)
        {
            this.x = x;
            this.y = y;
        }
    }




    //Metodo constructor, recibe el ancho y alto del laberinto
    public MazeGeneratorLogic(int width=1, int height=1)
    {
        Width = width;
        Height = height;
        Grid = new int[Width, Height];
        //se inicia con todo el el laberinto lleno de paredes
        for(int x=0;x<Width;x++)
        {
            for(int y=0;y<Height;y++)
            {
                Grid[x, y] = 1; //1 es una pared, 0 es un camino
            }
        }
    } 

    //Metodo con algoritmo para generar el laberinto, recibe las coordenadas de inicio.
    //seed: si se proporciona, el laberinto es 100% reproducible (mismo seed = mismo laberinto).
    //Esto es imprescindible para entrenamiento determinista, tests y conjuntos de validacion.
    public void GenerateMaze(int startX = 1, int startY = 1, int? seed = null)
    {
        #region  Codiciones iniciales
        //se crea una pila para almacenar las celdas por las que ya paso el algoritmo
        Stack<MazeCell> stack = new Stack<MazeCell>(); 

        //Generador de numeros aleatorios C# (con semilla opcional para reproducibilidad)
        System.Random rng = seed.HasValue ? new System.Random(seed.Value) : new System.Random();

        // nos aseguramos de que la celda de inicio sea un camino y la añadimos a la pila
        Grid [startX, startY] = 0; // se marca como camino
        stack.Push(new MazeCell(startX, startY)); // se añade a la pila la celda inicial
        #endregion

        //Bucle principal del algoritmo, mientras haya celdas en la pila sigue 
        while(stack.Count > 0)
        {
            //celda actual "cima de la pila"
            MazeCell current = stack.Peek();

            //obtenemos los vecinos validos desde la celda actual
            List<MazeCell> vecinos = GetVecinosNoVisitados(current.x, current.y);


            if (vecinos.Count > 0)
            {
                //elegimos un vecino aleatorio de la lista
                MazeCell chosen = vecinos[rng.Next(vecinos.Count)];
                
                //calculamos y rompemos la pared intermedia (wallX,wallY) entre la celda actual y la elegida
                int wallX = (current.x + chosen.x) / 2;
                int wallY = (current.y + chosen.y) / 2;
                Grid[wallX, wallY] = 0; // se guarda como camino la celda intermedia

                // volvemos la celda destino camino  y actualizamos la cabeza de fila (avanzamos)
                Grid[chosen.x, chosen.y] = 0; // se marca como camino
                stack.Push(chosen); // se añade el vecino elegido a la pila "avanzamos"
            }
            else
            {
                //si no hay vecinos validos, retrocedemos a la ubicacion anterior sacando la celda actual de la pila
                stack.Pop();
            }
        }
    }


    //metodo para obtener vecinos no visitados
    private List<MazeCell> GetVecinosNoVisitados(int x, int y)
    {
        List<MazeCell> vecinos = new List<MazeCell>();

        
        //se deben dar saltos de 2 en 2
        //eje Y negativo hacia arriba se recorre de arriba hacia abajo y  de izquierda a derecha
        //direcciones posibles 2D Derecha (2,0),Abajo(0,2),Izquierda(-2,0),Arriba(0,-2)
        int[] dx={2,0,-2,0};
        int[] dy={0,2,0,-2};

        //recorremos las direcciones
        for (int i = 0; i < 4; i++)
        {
            //celdas vecinas de coordenadas actuales avance 2 en 2
            int nx=x+dx[i];
            int ny=y+dy[i];

            //verificacion de salida del mapa (borde de seguridad de 1 celda de grosor. solo entran celdas de(1,1) hasta (Witdth-1,Height-1))
            if (nx>0 && nx<Width-1 && ny>0 && ny<Height-1)
            {
                //si la celda (nx,ny) es 1 (pared) entonces es un vecino valido lo añadimos a la lista
                if (Grid[nx, ny] == 1)
                {
                    vecinos.Add(new MazeCell(nx, ny));
                }
            } 
        }
        //luego de acabar el for retornamos la lilsta de vecinos validos
        return vecinos;
    }

}

