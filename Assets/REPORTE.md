# ArturoMaze — Reporte tecnico

**Trabajo academico — Master en Videojuegos**


|               |                                                      |
| ------------- | ---------------------------------------------------- |
| **Autor**     | Dylan Saenz                                          |
| **Email**     | [dnsaenzc@gmail.com](mailto:dnsaenzc@gmail.com)      |
| **Copyright** | (c) 2026 Dylan Saenz. Todos los derechos reservados. |
| **Motor**     | Unity 6.x (URP)                                      |
| **Lenguaje**  | C# (.NET / Unity)                                    |


---

## Indice

- [ArturoMaze — Reporte tecnico](#arturomaze--reporte-tecnico)
  - [Indice](#indice)
  - [1. Resumen ejecutivo](#1-resumen-ejecutivo)
  - [2. Contexto y objetivo](#2-contexto-y-objetivo)
    - [Problema](#problema)
    - [Enfoque elegido](#enfoque-elegido)
    - [Objetivo medible](#objetivo-medible)
  - [3. Los tres modos del proyecto](#3-los-tres-modos-del-proyecto)
    - [Vista general](#vista-general)
    - [Prefabs de jugador](#prefabs-de-jugador)
  - [4. Arquitectura del sistema](#4-arquitectura-del-sistema)
    - [Pipeline de datos](#pipeline-de-datos)
    - [Separacion Unity / C# puro](#separacion-unity--c-puro)
  - [5. Generacion del laberinto](#5-generacion-del-laberinto)
  - [6. Red neuronal y sensores](#6-red-neuronal-y-sensores)
    - [Arquitectura](#arquitectura)
    - [Vector de entradas (16 valores)](#vector-de-entradas-16-valores)
    - [Salidas (4)](#salidas-4)
  - [7. Politica de decision y movimiento](#7-politica-de-decision-y-movimiento)
    - [Rescate anti-bucle (garantia de completitud)](#rescate-anti-bucle-garantia-de-completitud)
  - [8. Fitness y entrenamiento evolutivo](#8-fitness-y-entrenamiento-evolutivo)
    - [Escala de fitness \[0, 3\]](#escala-de-fitness-0-3)
    - [Algoritmo genetico](#algoritmo-genetico)
    - [Entrenamiento en 2 etapas](#entrenamiento-en-2-etapas)
  - [9. Modo entrenamiento: consola y Unity headless](#9-modo-entrenamiento-consola-y-unity-headless)
    - [9.1 SimHarness (consola) — metodo principal](#91-simharness-consola--metodo-principal)
    - [9.2 HeadlessTrainer (Unity)](#92-headlesstrainer-unity)
  - [10. Modo IA: inferencia con ArturoAI](#10-modo-ia-inferencia-con-arturoai)
    - [Configuracion](#configuracion)
    - [Flujo en runtime](#flujo-en-runtime)
  - [11. Modo jugador: control humano](#11-modo-jugador-control-humano)
    - [Controles](#controles)
    - [Flujo](#flujo)
    - [Proposito pedagogico](#proposito-pedagogico)
  - [12. Resultados y benchmark](#12-resultados-y-benchmark)
    - [Benchmark final (200 laberintos test, semillas 2.000.000+)](#benchmark-final-200-laberintos-test-semillas-2000000)
    - [Lecturas clave](#lecturas-clave)
    - [Tiempos de entrenamiento (SimHarness, Release)](#tiempos-de-entrenamiento-simharness-release)
  - [13. Limites teoricos](#13-limites-teoricos)
  - [14. Fortalezas y debilidades del proyecto](#14-fortalezas-y-debilidades-del-proyecto)
    - [Fortalezas](#fortalezas)
    - [Debilidades y limitaciones](#debilidades-y-limitaciones)
    - [Evolucion del proyecto (lecciones aprendidas)](#evolucion-del-proyecto-lecciones-aprendidas)
  - [15. Reproducibilidad](#15-reproducibilidad)
  - [16. Tests automatizados](#16-tests-automatizados)
  - [17. Solucion de problemas](#17-solucion-de-problemas)
  - [18. Referencia de scripts](#18-referencia-de-scripts)
    - [Nucleo IA (C# puro)](#nucleo-ia-c-puro)
    - [Unity](#unity)
    - [Harness externo](#harness-externo)

---

## 1. Resumen ejecutivo

ArturoMaze implementa un pipeline completo de **neuroevolucion** para resolver laberintos procedurales en 3D. Un algoritmo genetico optimiza los pesos de una red neuronal feedforward que, usando solo sensores locales, debe:

1. Encontrar y recoger una **llave** colocada aleatoriamente en el laberinto.
2. Llegar a la **salida** (inicialmente bloqueada hasta tener la llave).

El nucleo de simulacion esta escrito en **C# puro** (sin dependencias de Unity) y se comparte entre:

- **SimHarness** — entrenamiento por consola, reproducible y rapido (~1,5 min por experimento completo).
- **HeadlessTrainer** — mismo motor dentro del editor Unity.
- **ArturoAI** — agente de inferencia que carga el cerebro entrenado y juega en escena.

El campeon actual (`arturo_v2_wr100_eff91.json`) alcanza **99,5 % de victorias** en 200 laberintos de test nunca vistos, con **eficiencia mediana 0,844** (camino real vs camino optimo BFS), superando ampliamente a la regla Tremaux pura (0,583) y acercandose al techo impuesto por la exploracion online.

---

## 2. Contexto y objetivo

### Problema

Disenar un agente autonomo capaz de resolver laberintos **arbitrarios** generados proceduralmente, sin conocer el mapa de antemano, usando unicamente percepcion local.

### Enfoque elegido

**Neuroevolucion** (algoritmo genetico sobre pesos de red neuronal) en lugar de aprendizaje por refuerzo clasico. Ventajas para este dominio:

- No requiere millones de pasos de simulacion acoplados a un motor fisico.
- El fitness puede disenarse con criterios claros y monotonicos (progreso BFS, victoria, eficiencia).
- La simulacion headless es determinista y reproducible por semilla.

### Objetivo medible


| Metrica                          | Meta                             | Resultado                                 |
| -------------------------------- | -------------------------------- | ----------------------------------------- |
| Tasa de exito (test held-out)    | ~100 %                           | **99,5 %** (100 % sin limite de pasos)    |
| Eficiencia mediana vs A* offline | Maximizar                        | **0,844** (techo empirico ~0,84)          |
| Generalizacion                   | Resolver laberintos nunca vistos | Validado en 200 laberintos independientes |


---

## 3. Los tres modos del proyecto

### Vista general


| Modo              | Escena / herramienta              | Componente clave          | Proposito                                        |
| ----------------- | --------------------------------- | ------------------------- | ------------------------------------------------ |
| **Jugador**       | `PlayerMODE.unity`                | `PlayerController`        | Demostrar la mecanica del juego; baseline humano |
| **IA**            | `IAMODE.unity`                    | `ArturoAI` + cerebro JSON | Observar el agente entrenado resolver laberintos |
| **Entrenamiento** | `SimHarness/` o `HeadlessTrainer` | `EvolutionEngine`         | Evolucionar y guardar cerebros                   |


```
                    +------------------+
                    |  MazeSpawner3D   |
                    +--------+---------+
                             |
              +--------------+--------------+
              |                             |
     PlayerController                  ArturoAI
     (modo jugador)                   (modo IA)
              |                             |
              +--------------+--------------+
                             |
                    laberinto 21x21
                    llave + salida

     EvolutionEngine  ----train---->  arturo_v2.json  ----load---->  ArturoAI
          ^                                    |
     SimHarness                          HeadlessTrainer
     (consola)                           (Unity editor)
```

### Prefabs de jugador


| Prefab                    | Script activo      | Escena       |
| ------------------------- | ------------------ | ------------ |
| `PlayerCube.prefab`       | `PlayerController` | `PlayerMODE` |
| `PlayerCubeIALOAD.prefab` | `ArturoAI`         | `IAMODE`     |


`MazeSpawner3D` siempre instancia `playerPrefab` en la celda de inicio. Al ganar (humano o IA), destruye el jugador anterior y crea uno nuevo con estado limpio.

---

## 4. Arquitectura del sistema

### Pipeline de datos

```
MazeGeneratorLogic (DFS, semilla opcional)
        |
SimMaze (grid, BFS a llave/salida, raycast DDA)
        |
MazeEpisode (episodio: sensores, mascara, slide, fitness)
        |
Brain (16->24->4, tanh, bias, mutacion gaussiana)
        |
EvolutionEngine (AG: K laberintos/gen, elitismo, validacion held-out)
        |
BrainSerializer (JSON) -> ArturoBrains/ -> ArturoAI (inferencia Unity)
```

### Separacion Unity / C# puro


| Capa      | Archivos                                                          | Ejecutable en             |
| --------- | ----------------------------------------------------------------- | ------------------------- |
| **Puro**  | `Brain.cs`, `MazeGeneratorLogic.cs`, `Sim/`*                      | Consola, tests, Unity     |
| **Unity** | `ArturoAI`, `MazeSpawner3D`, `HeadlessTrainer`, `BrainSerializer` | Solo editor/runtime Unity |


Esta separacion permite entrenar **cientos de episodios por segundo** en consola mientras Unity se reserva para visualizacion e inferencia.

---

## 5. Generacion del laberinto

**Script:** `MazeGeneratorLogic.cs`

- Algoritmo **DFS** (Depth-First Search o Búsqueda en Profundidad) sobre una rejilla impar (21x21 por defecto).
- Celda `1` = pared, celda `0` = camino libre.
- Posicion de inicio fija: `(1, 1)`.
- Posicion de salida fija: `(width-2, height-2)`.
- Posicion de llave: celda libre aleatoria.

En Unity, `MazeSpawner3D` instancia prefabs de muro, llave y salida segun el grid generado.

**Reproducibilidad:** el generador acepta una semilla opcional; `SimHarness` y `EvolutionEngine` usan semillas derivadas de una semilla maestra para garantizar experimentos identicos.

---

## 6. Red neuronal y sensores

**Script:** `Brain.cs`

### Arquitectura


| Capa    | Neuronas | Activacion |
| ------- | -------- | ---------- |
| Entrada | 16       | —          |
| Oculta  | 24       | tanh       |
| Salida  | 4        | tanh       |


Incluye **bias** en capa oculta y de salida. Mutacion **gaussiana** (Box-Muller) con trazabilidad de linaje (`lineageId`, `parentLineageId`).

### Vector de entradas (16 valores)


| Indice | Sensor               | Descripcion                                  |
| ------ | -------------------- | -------------------------------------------- |
| 0–3    | Raycast cardinal     | forward, back, left, right (distancia/20)    |
| 4–7    | Raycast diagonal     | 4 diagonales normalizadas                    |
| 8–9    | Brujula              | Direccion al objetivo (llave o salida) / 1,5 |
| 10     | Visitas celda actual | `1 - 1/(1+v)` — sin saturacion               |
| 11     | Flag llave           | 0 = busca llave, 1 = busca salida            |
| 12–15  | Visitas vecinos      | forward, back, left, right (base Tremaux)    |


**Codificacion de visitas:** `1 - 1/(1+v)` distingue 1 vs 5 vs 20 visitas y permanece acotada en [0, 1).

### Salidas (4)

forward, back, left, right → **argmax** con mascara de paredes y no-regreso.

---

## 7. Politica de decision y movimiento

La logica es **identica** en `MazeEpisode` (simulacion) y `ArturoAI` (Unity):

1. **Action masking:** anular salidas que apuntan a pared o a la celda anterior (salvo unica opcion o tras recoger llave).
2. **Argmax** sobre salidas validas (decision de la red).
3. **Movimiento slide:** avanzar en linea recta hasta pared frontal o abertura lateral (decision solo en cruces).
4. **Recogida de llave:** al pisar la celda de la llave, el objetivo cambia a la salida y se activa `forzarLibertadMovimiento` (evita quedar bloqueado encima de la llave).

### Rescate anti-bucle (garantia de completitud)

Si la celda actual fue pisada **≥ 4 veces**, la decision pasa a **Tremaux exacto**: elegir el vecino valido con **menos visitas raw**, desempate por salida de la red.

Esta regla hace la politica **completa**: con tiempo suficiente siempre resuelve el laberinto — la misma garantia de exito que un oraculo offline. Implementado en `MazeEpisode.ChooseAction` y `ArturoAI.ThinkAndMove`.

---

## 8. Fitness y entrenamiento evolutivo

**Script:** `Sim/EvolutionEngine.cs`, `Sim/MazeEpisode.cs`

### Escala de fitness [0, 3]


| Rango  | Significado                                                   |
| ------ | ------------------------------------------------------------- |
| [0, 1) | Progreso geodesico (BFS) hacia la llave                       |
| [1, 2) | Llave conseguida + progreso BFS hacia la salida               |
| [2, 3] | Victoria + **eficiencia**: `2 + camino_optimo / pasos_reales` |


Propiedades:

- Ningun comportamiento parasito (vagar, explorar) supera conseguir la llave; ninguna llave supera la victoria.
- Dentro de victorias manda la eficiencia: camino optimo → 3,0; dar vueltas → apenas sobre 2,0.
- Campeon seleccionado por: **win rate** primero, luego **mediana de eficiencia**.

### Algoritmo genetico


| Parametro                     | Valor por defecto |
| ----------------------------- | ----------------- |
| Poblacion                     | 150               |
| Laberintos por generacion (K) | 4                 |
| Tamano laberinto              | 21 x 21           |
| Validacion held-out           | 30 laberintos     |
| Semilla maestra               | 12345             |


**Anti-memorizacion:** cada generacion evalua en K laberintos **nuevos** (mismos K para toda la poblacion — common random numbers). Entrenar en un solo laberinto fijo selecciona memorizadores, no solucionadores.

**Validacion held-out:** conjunto de 30 laberintos con semillas reservadas (base 1.000.000) nunca usadas en entrenamiento. El cerebro guardado es el mejor en validacion, no el de mayor fitness de entrenamiento.

### Entrenamiento en 2 etapas


| Etapa              | Poblacion inicial                                   | Presupuesto pasos | Objetivo                                  |
| ------------------ | --------------------------------------------------- | ----------------- | ----------------------------------------- |
| **1 — Robustez**   | Aleatoria                                           | W x H x 2         | Win 100 % en validacion                   |
| **2 — Eficiencia** | Clones + mutacion fina (σ=0,05) del campeon etapa 1 | W x H x 1,5       | Maximizar eficiencia sin perder win 100 % |


---

## 9. Modo entrenamiento: consola y Unity headless

### 9.1 SimHarness (consola) — metodo principal

**Ubicacion:** `SimHarness/`

Compila y ejecuta el **mismo codigo C# puro** que Unity.

```powershell
cd SimHarness
dotnet run -c Release -- checks      # controles cientificos (~3 s)
dotnet run -c Release -- benchmark   # benchmark campeon vs Tremaux vs BFS-oracle
dotnet run -c Release                # controles + benchmark + entrenamiento 2 etapas + test final
```

**Controles cientificos** verifican:

- 100 laberintos resolubles (inicio → llave → salida)
- Reproducibilidad por semilla
- Oraculo BFS resuelve 50/50 con reglas del juego
- Determinismo de red, clones, roundtrip JSON
- Orden del fitness (victoria > llave > progreso)
- Smoke test: evolucion mejora en 40 generaciones

**Salidas:**


| Archivo                     | Ubicacion                                             |
| --------------------------- | ----------------------------------------------------- |
| Cerebro campeon             | `Assets/Prefabs/ArturoBrains/arturo_console_wr*.json` |
| Curva aprendizaje (CSV)     | `TrainingLogs/train_console_seed12345.csv`            |
| Test final (200 laberintos) | Impreso en consola                                    |


**Metrica honesta:** el % del test final (semillas ≥ 2.000.000) es la generalizacion real. El % de validacion (30 laberintos) puede sesgarse ligeramente al alza porque selecciona al campeon.

### 9.2 HeadlessTrainer (Unity)

**Script:** `HeadlessTrainer.cs`

1. Crear GameObject vacio en escena (p. ej. `HeadlessTraining`).
2. Anadir componente `HeadlessTrainer`.
3. Ajustar parametros en Inspector (poblacion, semilla, generaciones max, etc.).
4. **No requiere** laberinto en escena ni `MazeSpawner3D`.
5. Pulsar **Play**.

**Salidas:**

- Logs en consola Unity cada `validateEvery` generaciones
- CSV en `TrainingLogs/train_seed*.csv`
- Cerebros en `Assets/Prefabs/ArturoBrains/arturo_evo_v*.json`
- Copia en `PlayerPrefs` clave `ArturoBrainMaster`

---

## 10. Modo IA: inferencia con ArturoAI

**Escena:** `IAMODE.unity`  
**Prefab:** `PlayerCubeIALOAD.prefab`  
**Script:** `ArturoAI.cs`  
**Cerebro:** `Assets/Prefabs/ArturoBrains/arturo_v2_wr100_eff91.json`

### Configuracion

1. Escena con `MazeSpawner3D` y prefabs asignados.
2. `playerPrefab` = `PlayerCubeIALOAD` (solo `ArturoAI`, sin `PlayerController`).
3. En el prefab, `Brain Asset` → `arturo_v2_wr100_eff91.json`.
4. `wallLayer` = capa `Pared`.

### Flujo en runtime

1. Play → laberinto 21x21 + `Instantiate(playerPrefab)`.
2. `MazeSpawner3D` llama a `ArturoAI.ResetForNewMaze(key, exit, startPos)` con referencias directas (evita bug de `FindWithTag` al regenerar).
3. En cada frame, `ThinkAndMove()` construye 16 entradas, ejecuta la red, aplica mascara y slide.
4. Al recoger llave → objetivo cambia a salida, color amarillo, puerta desbloqueada.
5. Al ganar → color verde, `GenerarMaze()` → nuevo laberinto con jugador limpio.

---

## 11. Modo jugador: control humano

**Escena:** `PlayerMODE.unity`  
**Prefab:** `PlayerCube.prefab`  
**Script:** `PlayerController.cs`

### Controles

- **Flechas del teclado** para mover el cubo.
- Mecanica identica al agente IA: movimiento por celdas con slide en pasillos.
- Camara cenital (`CameraCinematica`) que baja al primer movimiento.

### Flujo

1. Play → laberinto generado + jugador en inicio.
2. Recoger llave (esfera amarilla) → salida desbloqueada (`ExitController`).
3. Llegar a salida con llave → `PlayerController` llama a `GenerarMaze()` → nuevo laberinto.

### Proposito pedagogico

Permite comparar directamente la dificultad humana vs la del agente entrenado en el **mismo tipo de laberinto** con las **mismas reglas**.

---

## 12. Resultados y benchmark

### Benchmark final (200 laberintos test, semillas 2.000.000+)


| Politica                       | Win        | Llave  | Efic. mediana | P10 efic. | Bucles severos | Backtrack/ep |
| ------------------------------ | ---------- | ------ | ------------- | --------- | -------------- | ------------ |
| **Champion v2 (NN + rescate)** | **99,5 %** | 100 %  | **0,844**     | 0,40      | **0**          | 25,2         |
| Tremaux puro                   | 100 %      | 100 %  | 0,583         | 0,23      | 0              | 45,7         |
| BFS-oracle (A*)                | 100 %      | 100 %  | 1,000         | 0,95      | 0              | 0,9          |


### Lecturas clave

- *Exito igualado con A:** el rescate hace la politica completa; el unico fallo con presupuesto 882 pasos desaparece sin limite de pasos (en Unity no hay limite → 100 % real).
- **La NN aporta valor:** eficiencia 0,844 vs 0,583 Tremaux puro — ~45 % mejor que la regla sola.
- **Coste del rescate:** sin el, eficiencia sube (0,905) pero win rate cae al 79 % por bucles. Con el, cero bucles severos.

### Tiempos de entrenamiento (SimHarness, Release)


| Fase                                        | Duracion           |
| ------------------------------------------- | ------------------ |
| Etapa 1 (win 100 % validacion)              | ~25 generaciones   |
| Etapa 2 (eficiencia 0,58 → 0,91 validacion) | ~1200 generaciones |
| **Total**                                   | **~1,5 min**       |


**Cerebro recomendado:** `Assets/Prefabs/ArturoBrains/arturo_v2_wr100_eff91.json`

>  Usar siempre cerebros `arturo_v2_`*.

---

## 13. Limites teoricos

**A estrella** conoce **todo el mapa** antes del primer paso (busqueda *offline*). El agente decide con **sensores locales** descubriendo el laberinto al andar (busqueda *online*): en un cruce no puede saber si un pasillo es atajo o callejon sin entrar.

Ningun algoritmo online iguala siempre al offline — resultado clasico de teoria de exploracion de grafos, no limitacion de la red.

**Objetivo medible alcanzado:**

- Exito ~100 % (igualado en la practica).
- Eficiencia lo mas cercana posible a 1,0 (techo empirico ~0,84 mediana).

**Ventaja de la NN:** decide en **tiempo real por forward pass**, sin replanificar el mapa — propiedad util para laberintos dinamicos futuros.

---

## 14. Fortalezas y debilidades del proyecto

### Fortalezas


| Aspecto                      | Detalle                                                                          |
| ---------------------------- | -------------------------------------------------------------------------------- |
| **Arquitectura dual**        | Mismo codigo C# puro en consola y Unity; entrenamiento rapido y reproducible     |
| **Validacion honesta**       | Conjunto held-out + test final de 200 laberintos independientes                  |
| **Fitness bien disenado**    | Monotono, basado en BFS real, premia eficiencia dentro de victorias              |
| **Paridad sim/juego**        | `MazeEpisode` replica exactamente `ArturoAI` (sensores, mascara, slide, rescate) |
| **Tres modos claros**        | Jugador, IA e entrenamiento separados y documentados                             |
| **Tests automatizados**      | Unity Test Runner + controles en SimHarness                                      |
| **Resultados cuantificados** | Benchmark contra Tremaux, oraculo BFS y variantes ablation                       |


### Debilidades y limitaciones


| Aspecto                    | Detalle                                                                            |
| -------------------------- | ---------------------------------------------------------------------------------- |
| **Eficiencia vs A***       | Gap 0,844 → 1,0 por naturaleza online/offline; no eliminable con esta arquitectura |
| **Rescate Tremaux**        | Garantiza exito pero interviene en bucles; sin el, win rate cae al 79 %            |
| **Red pequena**            | 16→24→4 (~400 pesos); capacidad limitada para politicas mas complejas              |
| **Sin aprendizaje online** | Cerebro fijo tras entrenamiento; no se adapta a laberintos en tiempo real          |
| **Visual minimalista**     | Cubos y esferas; foco en IA, no en produccion visual                               |
| **Dependencia Unity 6**    | Version especifica del motor; migracion requiere pruebas                           |


### Evolucion del proyecto (lecciones aprendidas)

Durante el desarrollo se identificaron y corrigieron problemas criticos:

1. **Desajuste entrenamiento/inferencia** — escalas de brujula y numero de entradas diferentes entre simulacion y juego.
2. **Codificacion de visitas saturada** — causaba congelamiento en bucles; reemplazada por `1 - 1/(1+v)`.
3. **Referencias stale al regenerar** — `FindWithTag` capturaba llave/salida del laberinto anterior; corregido con `ResetForNewMaze()`.
4. **Fitness antiguo basado en exploracion** — reemplazado por fitness BFS denso y monotono.

---

## 15. Reproducibilidad

1. Fijar `MasterSeed` / `masterSeed` (p. ej. `12345`).
2. Ejecutar `dotnet run -c Release` en `SimHarness/` o Play con `HeadlessTrainer`.
3. Comparar CSV en `TrainingLogs/` (columnas: `generation`, `best_fitness`, `val_winrate`, etc.).
4. Cargar JSON resultante en `ArturoAI.brainAsset`.
5. Probar en Unity con escena `IAMODE`.

---

## 16. Tests automatizados

**Ubicacion:** `Assets/Scripts/Test/`


| Suite       | Que verifica                                               |
| ----------- | ---------------------------------------------------------- |
| `MazeTests` | Generacion basica del laberinto                            |
| `SimTests`  | Oraculo BFS, fitness, roundtrip JSON, smoke test evolucion |


**Unity:** Window → General → Test Runner → Edit Mode.

**Consola:** `dotnet run -c Release -- checks` en `SimHarness/`.

---

## 17. Solucion de problemas


| Sintoma                                           | Causa probable                                   | Accion                                                      |
| ------------------------------------------------- | ------------------------------------------------ | ----------------------------------------------------------- |
| Arturo paralizado en 2.º laberinto al coger llave | Referencias stale                                | Usar `ResetForNewMaze`; prefab solo con `ArturoAI`          |
| Dos scripts peleando en el cubo                   | `PlayerController` y `ArturoAI` activos a la vez | Un prefab por modo; solo un script activo                   |
| Cerebro JSON juega mal                            | Formato/codificacion incompatible                | Usar cerebros `arturo_v2_`*                                 |
| Test final << validacion                          | Normal                                           | Validacion sesga al campeon; confiar en test 200 laberintos |
| SimHarness no compila                             | .NET SDK ausente o version incorrecta            | Instalar .NET SDK 10+                                       |


---

## 18. Referencia de scripts

### Nucleo IA (C# puro)


| Script                   | Funcion                                             |
| ------------------------ | --------------------------------------------------- |
| `Brain.cs`               | Red feedforward, mutacion, clonacion, serializacion |
| `MazeGeneratorLogic.cs`  | Laberinto DFS con semilla                           |
| `Sim/SimMaze.cs`         | Grid, BFS, raycast DDA                              |
| `Sim/MazeEpisode.cs`     | Episodio, sensores, fitness, rescate                |
| `Sim/EvolutionEngine.cs` | Algoritmo genetico, validacion, CSV                 |


### Unity


| Script                | Funcion                                   |
| --------------------- | ----------------------------------------- |
| `HeadlessTrainer.cs`  | Entrenamiento evolutivo en editor         |
| `ArturoAI.cs`         | Inferencia con cerebro JSON               |
| `MazeSpawner3D.cs`    | Generacion 3D e instanciacion del jugador |
| `PlayerController.cs` | Control humano                            |
| `ExitController.cs`   | Visual puerta bloqueada/desbloqueada      |
| `CameraCinematica.cs` | Camara cenital dinamica                   |
| `BrainSerializer.cs`  | JSON via JsonUtility                      |


### Harness externo


| Ruta                           | Funcion                                    |
| ------------------------------ | ------------------------------------------ |
| `SimHarness/Program.cs`        | CLI: controles + entrenamiento + benchmark |
| `SimHarness/SimHarness.csproj` | Compila los mismos `.cs` puros que Unity   |


---

**Copyright (c) 2026 Dylan Saenz** [dnsaenzc@gmail.com](mailto:dnsaenzc@gmail.com). Todos los derechos reservados.