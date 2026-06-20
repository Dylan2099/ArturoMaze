# ArturoMaze

**Neuroevolucion para resolver laberintos procedurales en Unity**

Trabajo academico — Master en Videojuegos  
**Autor:** Dylan Saenz · **Contacto:** dnsaenzc@gmail.com  
**Copyright (c) 2026 Dylan Saenz.** Todos los derechos reservados.

---

## Descripcion

ArturoMaze es un proyecto de inteligencia artificial que entrena, mediante un algoritmo genetico, una red neuronal feedforward capaz de resolver laberintos 3D generados proceduralmente. El agente debe encontrar una llave, recogerla y llegar a la salida usando solo informacion local (raycasts, brujula y memoria de visitas).

El mismo nucleo de simulacion (C# puro) se ejecuta tanto en Unity como en consola (`SimHarness`), garantizando que lo entrenado fuera del editor es identico a lo que juega en escena.

### Tres modos del proyecto

| Modo | Escena / herramienta | Que hace |
|------|----------------------|----------|
| **Jugador** | `Assets/Scenes/PlayerMODE.unity` | Control humano con teclado (`PlayerController`) |
| **IA (inferencia)** | `Assets/Scenes/IAMODE.unity` | El agente Arturo resuelve laberintos con un cerebro entrenado (`ArturoAI`) |
| **Entrenamiento** | `SimHarness/` (consola) o `HeadlessTrainer` (Unity) | Evoluciona poblaciones de redes y guarda cerebros JSON |

---

## Requisitos

- **Unity 6.x** (URP incluido en el proyecto)
- **.NET SDK 10+** (solo para `SimHarness` y entrenamiento por consola)
- Paquete **Test Framework** (`com.unity.test-framework`) — ya incluido

---

## Inicio rapido

### 1. Abrir en Unity

1. Clonar o descargar el repositorio.
2. Abrir la carpeta raiz con **Unity Hub**.
3. Esperar a que Unity importe los assets (primera apertura puede tardar).

### 2. Modo jugador

1. Abrir `Assets/Scenes/PlayerMODE.unity`.
2. Pulsar **Play**.
3. Mover el cubo con las flechas del teclado.
4. Recoge la llave (esfera amarilla) y llega a la salida (cubo verde). Al ganar, se genera un laberinto nuevo.

### 3. Modo IA

1. Abrir `Assets/Scenes/IAMODE.unity`.
2. Pulsar **Play**.
3. El prefab `PlayerCubeIALOAD` carga `ArturoAI` con el cerebro `arturo_v2_wr100_eff91.json`.
4. Observar como el agente resuelve laberintos de forma autonoma.

### 4. Entrenamiento (consola — recomendado)

```powershell
cd SimHarness
dotnet run -c Release -- checks      # controles cientificos (~3 s)
dotnet run -c Release -- benchmark   # benchmark vs Tremaux y BFS-oracle
dotnet run -c Release                # entrenamiento completo en 2 etapas
```

Salidas: cerebros en `Assets/Prefabs/ArturoBrains/` y curvas CSV en `TrainingLogs/`.

### 5. Entrenamiento (Unity headless)

1. Crear un GameObject vacio en cualquier escena.
2. Anadir el componente `HeadlessTrainer`.
3. Pulsar **Play** (no requiere laberinto en escena).

---

## Arquitectura

```
MazeGeneratorLogic (laberinto DFS, semilla reproducible)
        |
SimMaze + MazeEpisode (simulacion headless, mismas reglas que Unity)
        |
Brain (16 entradas -> 24 ocultas -> 4 salidas, tanh + bias)
        |
EvolutionEngine (AG determinista, K laberintos/gen, validacion held-out)
        |
BrainSerializer -> arturo_*.json -> ArturoAI (inferencia en Unity)
```

**Scripts principales**

| Script | Rol |
|--------|-----|
| `Brain.cs` | Red neuronal y mutacion gaussiana |
| `Sim/EvolutionEngine.cs` | Algoritmo genetico con validacion held-out |
| `Sim/MazeEpisode.cs` | Episodio completo, fitness BFS y rescate anti-bucle |
| `ArturoAI.cs` | Agente de inferencia en Unity |
| `PlayerController.cs` | Control humano |
| `MazeSpawner3D.cs` | Generacion 3D del laberinto e instanciacion del jugador |
| `HeadlessTrainer.cs` | Entrenamiento evolutivo dentro del editor |
| `SimHarness/Program.cs` | CLI de entrenamiento y benchmark |

---

## Resultados de referencia

Benchmark sobre **200 laberintos de test** (semillas nunca vistas en entrenamiento):

| Politica | Win rate | Eficiencia mediana |
|----------|----------|-------------------|
| **Champion v2 (NN + rescate Tremaux)** | **99,5 %** | **0,844** |
| Tremaux puro (regla, sin NN) | 100 % | 0,583 |
| BFS-oracle (A* offline) | 100 % | 1,000 |

Cerebro recomendado: `Assets/Prefabs/ArturoBrains/arturo_v2_wr100_eff91.json`

La red aprende a superar a la regla Tremaux pura en eficiencia (~45 % mejor) manteniendo tasa de exito practicamente total gracias al rescate anti-bucle.

---

## Estructura del repositorio

```
ArturoMaze/
├── Assets/
│   ├── ENTRENAMIENTO.md      # Reporte tecnico completo (informe del master)
│   ├── Scenes/
│   │   ├── PlayerMODE.unity  # Modo jugador
│   │   └── IAMODE.unity      # Modo IA
│   ├── Scripts/              # Codigo del juego y la IA
│   └── Prefabs/              # Cubos, llave, salida, cerebros JSON
├── SimHarness/               # Entrenamiento por consola (.NET)
├── TrainingLogs/             # CSV de entrenamiento y benchmark
├── Packages/                 # Dependencias Unity
├── ProjectSettings/
├── LICENSE
├── COPYRIGHT
└── README.md                 # Este archivo
```

---

## Tests automatizados

1. **Window → General → Test Runner** en Unity.
2. Pestaña **Edit Mode**.
3. Ejecutar `MazeTests` y `SimTests`.

Alternativamente: `dotnet run -c Release -- checks` en `SimHarness/`.

---

## Documentacion extendida

Para el informe tecnico completo (modos, red neuronal, fitness, limites teoricos, fortalezas y debilidades), consultar **[Assets/ENTRENAMIENTO.md](Assets/ENTRENAMIENTO.md)**.

---

## Licencia

Copyright (c) 2026 **Dylan Saenz** \<dnsaenzc@gmail.com\>.  
Todos los derechos reservados. Ver [LICENSE](LICENSE).
