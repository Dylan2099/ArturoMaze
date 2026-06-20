// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using System;
using System.Collections; // Necesario para las Corrutinas (IEnumerator)
using UnityEngine;

public class PlayerController : MonoBehaviour
{
    [Header("Configuración de Movimiento")]
    public float distanciaPaso = 1f;
    public float velocidadDeslizamiento = 15f; // Qué tan rápido viaja visualmente
    public LayerMask capaPared; 

    [Header("Estado del Jugador")]
    public bool tieneLlave = false;
    private bool seEstaMoviendo = false; // Nuestro "candado" para el Input
    
    private CameraCinematica camaraCinematica;

    void Awake()
    {
        // Usamos Awake porque se ejecuta ANTES de que la cámara se desemparente
        camaraCinematica = GetComponentInChildren<CameraCinematica>();
    }

    void Update()
    {
        // 1. Bloqueo total si el jugador ya se está deslizando
        if (seEstaMoviendo) return;

        // 2. NUEVO: Bloqueo si la cámara está en proceso de bajar (o si sigue arriba)
        if (camaraCinematica != null && camaraCinematica.estaArriba)
        {
            // Si presionas cualquier tecla de movimiento por primera vez
            if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow) ||
                Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow) ||
                Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow) ||
                Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow))
            {
                Debug.Log("¡Primer movimiento detectado! Bajando cámara y bloqueando jugador...");
                StartCoroutine(camaraCinematica.BajarAlJugador());
            }
            
            // Retornamos inmediatamente. No dejamos evaluar el movimiento normal hasta que 'estaArriba' sea false.
            return; 
        }

        // 3. Movimiento normal (solo se ejecuta cuando la cámara ya terminó de bajar)
        bool presionoTecla = false;
        Vector3 direccion = Vector3.zero;

        if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow)) { direccion = Vector3.forward; presionoTecla = true; }
        else if (Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.DownArrow)) { direccion = Vector3.back; presionoTecla = true; }
        else if (Input.GetKeyDown(KeyCode.A) || Input.GetKeyDown(KeyCode.LeftArrow)) { direccion = Vector3.left; presionoTecla = true; }
        else if (Input.GetKeyDown(KeyCode.D) || Input.GetKeyDown(KeyCode.RightArrow)) { direccion = Vector3.right; presionoTecla = true; }
        
        if (presionoTecla)
        {
            StartCoroutine(Deslizar(direccion));
        }
    }


    // Una Corrutina nos permite pausar la ejecución y reanudarla en el siguiente frame
    IEnumerator Deslizar(Vector3 direccion)
    {
        seEstaMoviendo = true;

        while (true)
        {
            // 1. Miramos si hay una pared justo enfrente
            bool chocaPared = Physics.Raycast(transform.position, direccion, distanciaPaso, capaPared);

            if (chocaPared)
            {
                break; // Hay pared enfrente, nos detenemos.
            }

            // 2. Nos movemos suavemente a la siguiente celda
            Vector3 posicionDestino = transform.position + (direccion * distanciaPaso);
            while (Vector3.Distance(transform.position, posicionDestino) > 0.01f)
            {
                transform.position = Vector3.MoveTowards(transform.position, posicionDestino, velocidadDeslizamiento * Time.deltaTime);
                yield return null; 
            }
            transform.position = posicionDestino; // Centramos matemáticamente

            // 3. NUEVO: Verificar intersecciones (Ojos laterales)
            // Calculamos hacia dónde quedan los lados basándonos en hacia dónde vamos
            Vector3 ladoIzquierdo = new Vector3(-direccion.z, 0, direccion.x);
            Vector3 ladoDerecho = new Vector3(direccion.z, 0, -direccion.x);

            // Disparamos láseres a los lados
            bool paredIzquierda = Physics.Raycast(transform.position, ladoIzquierdo, distanciaPaso, capaPared);
            bool paredDerecha = Physics.Raycast(transform.position, ladoDerecho, distanciaPaso, capaPared);

            // Si NO hay pared a la izquierda O NO hay pared a la derecha... ¡Es un cruce!
            if (!paredIzquierda || !paredDerecha)
            {
                break; // Nos detenemos para que el jugador pueda decidir si girar
            }
        }

        seEstaMoviendo = false;
    }

    // --- LÓGICA DE INTERACCIÓN (Idéntica a la anterior) ---
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Key"))
        {
            tieneLlave = true;
            Destroy(other.gameObject); 

            ExitController puerta = FindFirstObjectByType<ExitController>();
            if (puerta != null) puerta.Desbloquear();
        }
        else if (other.CompareTag("Exit"))
        {
            if (tieneLlave)
            {
                MazeSpawner3D spawner = FindFirstObjectByType<MazeSpawner3D>();
                if (spawner != null) spawner.GenerarMaze();
            }
            else
            {
                Debug.Log("¡Necesitas la llave primero!");
            }
        }
    }
}