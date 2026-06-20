// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System.Collections;
using UnityEngine;

public class CameraCinematica : MonoBehaviour
{
    private Transform jugador;
    private Vector3 posicionLocalOriginal;
    private Quaternion rotacionLocalOriginal;

    public bool estaArriba = true; // Para saber en qué estado estamos
    void Awake()
    {
        posicionLocalOriginal = transform.localPosition;
        rotacionLocalOriginal = transform.localRotation;
    }

    // El Spawner llamará a esto nada más crear el laberinto
    public void ConfigurarVistaGeneral(int anchoLaberinto, int altoLaberinto)
    {
        // 1. Guardamos quién es nuestro "padre" (el jugador) y nuestra posición ideal
        jugador = transform.parent;
        

        // 2. Nos independizamos temporalmente para que el jugador no nos arrastre
        transform.SetParent(null);

        // 3. Calculamos dónde queda el cielo del laberinto
        float centroX = (anchoLaberinto-1) / 2f;
        float centroZ = (altoLaberinto-1) / 2f;
        
        // Calculamos la altura dinámicamente: laberintos más grandes requieren una cámara más alta
        float altura = Mathf.Max(anchoLaberinto, altoLaberinto) * 1f; 

        // Nos teletransportamos arriba y miramos hacia abajo
        transform.position = new Vector3(centroX, altura, centroZ);
        transform.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    // Esta corrutina hace la animación de descenso
    public IEnumerator BajarAlJugador()
    {
        estaArriba = false;

        Vector3 posInicio = transform.position;
        Quaternion rotInicio = transform.rotation;

        float tiempo = 0f;
        float duracion = 1f; // Segundos que tarda en bajar

        while (tiempo < duracion)
        {
            tiempo += Time.deltaTime;
            float t = tiempo / duracion;

            // Fórmula matemática para suavizar el movimiento (Ease-in-out)
            float suavizado = t * t * (3f - 2f * t);

            // Como el jugador ya empezó a deslizarse, calculamos el destino en tiempo real
            Vector3 posDestino = jugador.position + jugador.TransformDirection(posicionLocalOriginal);
            Quaternion rotDestino = jugador.rotation * rotacionLocalOriginal;

            // Lerp (Linear Interpolation) viaja de A a B. Slerp hace lo mismo pero curvo (para rotaciones)
            transform.position = Vector3.Slerp(posInicio, posDestino, suavizado);
            transform.rotation = Quaternion.Slerp(rotInicio, rotDestino, suavizado);

            yield return null;
        }

        // 4. Al terminar, volvemos a pegarnos como hijos del jugador
        transform.SetParent(jugador);
        transform.localPosition = posicionLocalOriginal;
        transform.localRotation = rotacionLocalOriginal;
    }
}