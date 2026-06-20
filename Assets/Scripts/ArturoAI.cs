// Copyright (c) 2026 Dylan Saenz <dnsaenzc@gmail.com>. Todos los derechos reservados.

using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public class ArturoAI : MonoBehaviour
{
    [Header("Físicas")]
    public float stepDistance = 1.0f;
    public float slideVelocity = 15f;
    public LayerMask wallLayer;

    [Header("Cerebro")]
    [SerializeField] private TextAsset brainAsset;

    private Brain brain;
    private Transform target;
    private Transform keyTransform;
    private Transform exitTransform;
    private Vector2Int posicionAnterior;
    private bool isMoving = false;
    private bool hasKey = false;
    private bool isAlive = true;
    private bool forzarLibertadMovimiento = false;

    // Diccionario de visitas identico al de MazeEpisode para que las entradas
    // de memoria sean exactamente las mismas que en el entrenamiento.
    private Dictionary<Vector2Int, int> visitasPorCelda = new Dictionary<Vector2Int, int>();

    private Vector2Int GetGridPos(Vector3 pos) => new Vector2Int(Mathf.RoundToInt(pos.x), Mathf.RoundToInt(pos.z));

    void Start()
    {
        // El cerebro se carga aqui. Llave y salida las enlaza MazeSpawner3D
        // justo tras Instantiate(playerPrefab) via ResetForNewMaze().
        CargarCerebro();
    }

    void CargarCerebro()
    {
        if (brain != null) return;

        if (brainAsset != null)
        {
            brain = BrainSerializer.FromJson(brainAsset.text);
            Debug.Log($"<color=cyan>Cerebro cargado desde asset: {brainAsset.name}</color>");
        }
        else if (PlayerPrefs.HasKey("ArturoBrainMaster"))
        {
            string json = PlayerPrefs.GetString("ArturoBrainMaster");
            brain = BrainSerializer.FromJson(json);
            Debug.Log("<color=green>Cerebro cargado desde PlayerPrefs.</color>");
        }
        else
        {
            Debug.LogError("No hay cerebro asignado ni en PlayerPrefs.");
            isAlive = false;
        }
    }

    // Llamado por MazeSpawner3D al crear o regenerar un laberinto.
    // Enlaza referencias DIRECTAS (no FindWithTag) y reinicia el estado episodico.
    public void ResetForNewMaze(Transform key, Transform exit, Vector3 startPosition)
    {
        CargarCerebro();

        keyTransform = key;
        exitTransform = exit;
        target = keyTransform;

        transform.position = startPosition;
        posicionAnterior = GetGridPos(startPosition);

        hasKey = false;
        isAlive = brain != null;
        isMoving = false;
        forzarLibertadMovimiento = false;
        visitasPorCelda.Clear();

        StopAllCoroutines();

        var renderer = GetComponent<MeshRenderer>();
        if (renderer != null)
            renderer.material.color = Color.cyan;
    }

    void Update()
    {
        if (!isAlive || isMoving) return;
        ThinkAndMove();
    }

    void ThinkAndMove()
    {
        if (target == null) return;

        // Vector de entradas identico al de MazeEpisode (16 valores)
        float[] inputs = new float[16];

        inputs[0] = GetDistance(Vector3.forward);
        inputs[1] = GetDistance(Vector3.back);
        inputs[2] = GetDistance(Vector3.left);
        inputs[3] = GetDistance(Vector3.right);
        inputs[4] = GetDistance((Vector3.forward + Vector3.right).normalized);
        inputs[5] = GetDistance((Vector3.forward + Vector3.left).normalized);
        inputs[6] = GetDistance((Vector3.back + Vector3.right).normalized);
        inputs[7] = GetDistance((Vector3.back + Vector3.left).normalized);

        // Brujula: misma normalizacion que en entrenamiento (/1.5f)
        Vector3 directionToTarget = (target.position - transform.position).normalized;
        inputs[8] = directionToTarget.x / 1.5f;
        inputs[9] = directionToTarget.z / 1.5f;

        // Visitas a la celda actual (igual que MazeEpisode)
        Vector2Int celdaActualSensor = GetGridPos(transform.position);
        int visitas = VisitasRaw(celdaActualSensor.x, celdaActualSensor.y);
        inputs[10] = CodificarVisitas(visitas);

        // Flag de llave (igual que MazeEpisode)
        inputs[11] = hasKey ? 1f : 0f;

        // Entradas 12-15: visitas de las celdas vecinas (forward/back/left/right),
        // base de la estrategia tipo Tremaux aprendida en entrenamiento.
        inputs[12] = VisitasVecina(celdaActualSensor.x,     celdaActualSensor.y + 1);
        inputs[13] = VisitasVecina(celdaActualSensor.x,     celdaActualSensor.y - 1);
        inputs[14] = VisitasVecina(celdaActualSensor.x - 1, celdaActualSensor.y);
        inputs[15] = VisitasVecina(celdaActualSensor.x + 1, celdaActualSensor.y);

        float[] outputs = brain.Think(inputs);

        // Action Masking identico al de MazeEpisode
        bool libreAdelante    = !Physics.Raycast(transform.position, Vector3.forward, stepDistance, wallLayer);
        bool libreAtras       = !Physics.Raycast(transform.position, Vector3.back,    stepDistance, wallLayer);
        bool libreIzquierda   = !Physics.Raycast(transform.position, Vector3.left,    stepDistance, wallLayer);
        bool libreDerecha     = !Physics.Raycast(transform.position, Vector3.right,   stepDistance, wallLayer);

        Vector2Int celdaActual    = GetGridPos(transform.position);
        Vector2Int celdaAdelante  = new Vector2Int(celdaActual.x,     celdaActual.y + 1);
        Vector2Int celdaAtras     = new Vector2Int(celdaActual.x,     celdaActual.y - 1);
        Vector2Int celdaIzquierda = new Vector2Int(celdaActual.x - 1, celdaActual.y);
        Vector2Int celdaDerecha   = new Vector2Int(celdaActual.x + 1, celdaActual.y);

        int opcionesValidas = 0;
        if (libreAdelante)  opcionesValidas++;
        if (libreAtras)     opcionesValidas++;
        if (libreIzquierda) opcionesValidas++;
        if (libreDerecha)   opcionesValidas++;

        bool evitarRegreso = opcionesValidas > 1 && !forzarLibertadMovimiento;

        if (!libreAdelante   || (evitarRegreso && celdaAdelante  == posicionAnterior)) outputs[0] = -9999f;
        if (!libreAtras      || (evitarRegreso && celdaAtras     == posicionAnterior)) outputs[1] = -9999f;
        if (!libreIzquierda  || (evitarRegreso && celdaIzquierda == posicionAnterior)) outputs[2] = -9999f;
        if (!libreDerecha    || (evitarRegreso && celdaDerecha   == posicionAnterior)) outputs[3] = -9999f;

        // --- DECISION (con garantia anti-bucle, paridad con MazeEpisode.ChooseAction) ---
        // Si la celda actual ya fue pisada >= 4 veces, estamos en bucle: la accion
        // pasa a Tremaux exacto (vecino valido con MENOS visitas raw, desempate por
        // la salida de la red). En condiciones normales decide la red sola.
        bool[] libre = { libreAdelante && outputs[0] > -9000f,
                         libreAtras && outputs[1] > -9000f,
                         libreIzquierda && outputs[2] > -9000f,
                         libreDerecha && outputs[3] > -9000f };
        Vector2Int[] vecinas = { celdaAdelante, celdaAtras, celdaIzquierda, celdaDerecha };

        int action = 0;
        if (visitas >= 4)
        {
            int mejorVisitas = int.MaxValue;
            float mejorSalida = float.NegativeInfinity;
            for (int i = 0; i < 4; i++)
            {
                if (!libre[i]) continue;
                int nv = VisitasRaw(vecinas[i].x, vecinas[i].y);
                if (nv < mejorVisitas || (nv == mejorVisitas && outputs[i] > mejorSalida))
                {
                    mejorVisitas = nv;
                    mejorSalida = outputs[i];
                    action = i;
                }
            }
        }
        else
        {
            float maxOutput = outputs[0];
            for (int i = 1; i < outputs.Length; i++)
            {
                if (outputs[i] > maxOutput)
                {
                    maxOutput = outputs[i];
                    action = i;
                }
            }
        }

        Vector3 chosenDirection = Vector3.zero;
        switch (action)
        {
            case 0: chosenDirection = Vector3.forward; break;
            case 1: chosenDirection = Vector3.back;    break;
            case 2: chosenDirection = Vector3.left;    break;
            case 3: chosenDirection = Vector3.right;   break;
        }

        bool wallInWay = Physics.Raycast(transform.position, chosenDirection, stepDistance, wallLayer);
        if (wallInWay)
        {
            isAlive = false;
        }
        else
        {
            StartCoroutine(Slide(chosenDirection));
        }

        if (forzarLibertadMovimiento) forzarLibertadMovimiento = false;
    }

    int VisitasRaw(int x, int y)
    {
        visitasPorCelda.TryGetValue(new Vector2Int(x, y), out int v);
        return v;
    }

    // Codificacion sin saturacion: 1 - 1/(1+v). Distingue 1 vs 5 vs 20 visitas
    // (la version anterior clamp(v/4) se saturaba en 1.0 y cegaba a la red
    // dentro de bucles). DEBE coincidir con MazeEpisode.EncodeVisits.
    float CodificarVisitas(int v) => 1f - 1f / (1f + v);

    float VisitasVecina(int x, int y) => CodificarVisitas(VisitasRaw(x, y));

    float GetDistance(Vector3 direction)
    {
        RaycastHit hit;
        if (Physics.Raycast(transform.position, direction, out hit, 20f, wallLayer))
            return hit.distance / 20f;
        return 1f;
    }

    IEnumerator Slide(Vector3 direction)
    {
        isMoving = true;

        while (isAlive)
        {
            bool wallInWay = Physics.Raycast(transform.position, direction, stepDistance, wallLayer);
            if (wallInWay) break;

            Vector3 targetPosition = transform.position + (direction * stepDistance);
            while (Vector3.Distance(transform.position, targetPosition) > 0.01f)
            {
                transform.position = Vector3.MoveTowards(transform.position, targetPosition, slideVelocity * Time.deltaTime);
                yield return null;
            }
            transform.position = targetPosition;

            // Actualizar visitas para que input[10] refleje el estado real en juego
            Vector2Int celdaActual = GetGridPos(transform.position);
            if (visitasPorCelda.ContainsKey(celdaActual))
                visitasPorCelda[celdaActual]++;
            else
                visitasPorCelda[celdaActual] = 1;

            Vector3 LeftSide  = new Vector3(-direction.z, 0,  direction.x);
            Vector3 RightSide = new Vector3( direction.z, 0, -direction.x);

            bool wallOnLeft  = Physics.Raycast(transform.position, LeftSide,  stepDistance, wallLayer);
            bool wallOnRight = Physics.Raycast(transform.position, RightSide, stepDistance, wallLayer);

            if (!wallOnLeft || !wallOnRight) break;
        }

        posicionAnterior = GetGridPos(transform.position - (direction * stepDistance));
        isMoving = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Key") && !hasKey)
        {
            hasKey = true;
            target = exitTransform;
            GetComponent<MeshRenderer>().material.color = Color.yellow;
            forzarLibertadMovimiento = true;

            // Tras recoger la llave, ninguna direccion es "regreso": evita quedar
            // bloqueado en callejones sin salida justo encima de la llave.
            posicionAnterior = GetGridPos(transform.position);

            ExitController puerta = FindFirstObjectByType<ExitController>();
            if (puerta != null) puerta.Desbloquear();
        }
        else if (other.CompareTag("Exit") && hasKey)
        {
            GetComponent<MeshRenderer>().material.color = Color.green;
            Debug.Log("<color=green>Arturo ha resuelto el nivel con exito usando el cerebro cargado.</color>");

            MazeSpawner3D spawner = FindFirstObjectByType<MazeSpawner3D>();
            if (spawner != null)
                spawner.GenerarMaze();
            else
                isAlive = false;
        }
    }
}
