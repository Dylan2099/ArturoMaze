// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System.Collections.Generic;
using UnityEngine;

public class MazeSpawner3D : MonoBehaviour
{
    [Header("Tamaño del laberinto (Deben ser Impares)")]
    public int width = 21;
    public int height = 21;

    [Header("Prefabs")]
    public GameObject wallPrefab;
    public GameObject playerPrefab;  // PlayerController (humano) o ArturoAI (inferencia)
    public GameObject exitPrefab;
    public GameObject keyPrefab;

    private GameObject instanciaPlayer;
    private GameObject instanciaExit;
    private GameObject instanciaKey;

    void Start()
    {
        GenerarMundo3D();
    }

    public void GenerarMaze()
    {
        LimpiarLaberinto();
        GenerarMundo3D();
    }

    void LimpiarLaberinto()
    {
        foreach (Transform hijo in transform)
            Destroy(hijo.gameObject);

        if (instanciaKey != null)
            Destroy(instanciaKey);
        if (instanciaExit != null)
            Destroy(instanciaExit);
        if (instanciaPlayer != null)
            Destroy(instanciaPlayer);
    }

    void GenerarMundo3D()
    {
        MazeGeneratorLogic mazeLogic = new MazeGeneratorLogic(width, height);
        mazeLogic.GenerateMaze();

        List<Vector3> caminosLibres = new List<Vector3>();

        for (int x = 0; x < width; x++)
        {
            for (int y = 0; y < height; y++)
            {
                Vector3 posUnity = new Vector3(x, 0.5f, y);

                if (mazeLogic.Grid[x, y] == 1)
                    Instantiate(wallPrefab, posUnity, Quaternion.identity, transform);
                else
                    caminosLibres.Add(posUnity);
            }
        }

        Vector3 posInicio = new Vector3(1, 0.5f, 1);
        Vector3 posSalida = new Vector3(width - 2, 0.5f, height - 2);
        Vector3 posLlave = caminosLibres[Random.Range(0, caminosLibres.Count)];

        instanciaExit = Instantiate(exitPrefab, posSalida, Quaternion.identity);
        instanciaKey = Instantiate(keyPrefab, posLlave, Quaternion.identity);

        // Instancia el prefab asignado: PlayerController (modo jugador) o ArturoAI (modo IA).
        instanciaPlayer = Instantiate(playerPrefab, posInicio, Quaternion.identity);

        CameraCinematica cam = instanciaPlayer.GetComponentInChildren<CameraCinematica>();
        if (cam != null) cam.ConfigurarVistaGeneral(width, height);

        ArturoAI arturo = instanciaPlayer.GetComponent<ArturoAI>();
        if (arturo != null)
            arturo.ResetForNewMaze(instanciaKey.transform, instanciaExit.transform, posInicio);
    }
}
