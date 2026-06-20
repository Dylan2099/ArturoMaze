// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using NUnit.Framework;



public class MazeTests
{

    // edit mode test
    [Test]
    public void Generacion_Laberinto_Crea_Camino_Valido()
    {
        // Arrange
        int width = 11,height = 11; // Deben ser números impares para este algoritmo

        MazeGeneratorLogic maze = new MazeGeneratorLogic(width, height);

        // Act
        maze.GenerateMaze(1, 1);

        // Assert
        // Verificamos que el punto de inicio y el punto final sean caminos (0) y no paredes (1)
        Assert.AreEqual(0, maze.Grid[1, 1], "El punto de inicio debería ser un camino.");
        //Si el tamaño es 11, el índice máximo es 10 (width - 1) que debe ser un muro, entonces el camino final es (width - 2)
        Assert.AreEqual(0, maze.Grid[width - 2, height - 2], "El final del laberinto debería ser un camino.");
    }
}
