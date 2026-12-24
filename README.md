# 🕹️ PRIA03 - NetworkVariable

Proyecto de Unity para practicar una partida multijugador sencilla con Netcode for GameObjects. Incluye conexión como host o cliente, movimiento de jugadores, ataques, vida sincronizada y un cronómetro basado en el tiempo de red.

## 🧰 Requisitos

- Unity **6000.3.28f1**.
- Los paquetes del proyecto se restauran desde `Packages/manifest.json`, incluidos:
  - Netcode for GameObjects **2.14.0**
  - Input System **1.20.1**
  - Universal Render Pipeline **17.3.0**

## 🚀 Abrir y ejecutar

1. Abre el proyecto desde Unity Hub usando la versión indicada.
2. Abre `Assets/Scenes/SampleScene.unity`.
3. Pulsa **Play**.
4. Usa los botones de la interfaz para iniciar como **Host** o conectarte como **Client**. Para probar dos participantes, inicia un host y un cliente en instancias separadas y configura el transporte para que ambos se conecten al mismo host.

El host actúa como servidor y autoriza las conexiones. El límite de jugadores se configura en el componente `SimpleNetUI` (por defecto, 2 jugadores en total, incluido el host).

## 🎮 Controles

- **Mover:** `WASD` o flechas.
- **Saltar:** `Espacio`.
- **Atacar y empujar:** `Enter`.

Los controles están definidos en `Assets/InputSystem_Actions.inputactions`.

## ✨ Funcionalidades

- **Conexión:** `SimpleNetUI` inicia el host o cliente, muestra el estado de conexión y limita las conexiones entrantes mediante Connection Approval.
- **Spawn:** `CharacterMotorCC` selecciona un punto usando el `OwnerClientId`. Los puntos están en el prefab `Suelo` y llevan la etiqueta `Spawn`; con dos puntos, los dos primeros jugadores aparecen en ubicaciones distintas.
- **Movimiento:** `NetPredictedController` envía comandos de movimiento y salto, predice el movimiento del jugador propietario y reconcilia su posición con snapshots del servidor. `CharacterMotorCC` realiza la simulación del movimiento.
- **Ataque:** `Attack` envía la solicitud al servidor. Este busca jugadores cercanos, resta 10 puntos de vida y aplica un empujón. El ataque tiene un cooldown configurable en el Inspector.
- **Vida:** `PlayerStats` mantiene la vida como una `NetworkVariable<int>` legible por todos y modificable por el servidor. Empieza en 100; cuando llega a 0, el código actual la restablece a 100.
- **Cronómetro:** `MatchTimer` obtiene `NetworkManager.ServerTime.Time` y lo convierte a formato `MM:SS`. Solo actualiza el texto mientras el `NetworkManager` está escuchando; al iniciar el componente muestra `00:00` hasta que comienza una sesión. Netcode sincroniza el reloj del servidor con cada participante.

## 🧩 Scripts principales

| Script | Responsabilidad |
| --- | --- |
| `SimpleNetUI.cs` | Botones de host/cliente, estado de conexión y lista de objetos de jugador. |
| `NetPredictedController.cs` | Envío de comandos, predicción y reconciliación del movimiento en red. |
| `CharacterMotorCC.cs` | Simulación del movimiento, salto, spawn y fuerza externa. |
| `Attack.cs` | Ataque cercano, daño y empujón en el servidor. |
| `PlayerStats.cs` | Vida sincronizada y presentación del texto de vida. |
| `MatchTimer.cs` | Presentación local del tiempo sincronizado de Netcode. |
| `SpawnPoints.cs` | Referencias a los puntos de spawn de la escena. |

## ⚙️ Configuración en Unity

- En `NetworkManager`, comprueba el prefab de jugador y el transporte configurado.
- En `SimpleNetUI`, asigna los botones de **Host** y **Client** y el texto de estado.
- En `MatchTimer`, asigna el texto TMP al campo **Time Text**. El componente convierte los segundos transcurridos a `minutos:segundos` y elimina los decimales.
- En el prefab de jugador, revisa que estén configurados `NetworkObject`, `PlayerInput`, `CharacterMotorCC` y `NetPredictedController`.
- Si cambias los puntos de aparición, actualiza el array `points` del componente `SpawnPoints`.

## ⏱️ Nota sobre el cronómetro

El cronómetro actual muestra el tiempo de la sesión de red obtenido desde `ServerTime.Time`. No se reinicia automáticamente al empezar una ronda, morir un jugador, ganar una partida o expulsar a un cliente.

Al desconectar el host o detener la sesión de red, el texto deja de actualizarse. Si se une un cliente tarde, Netcode le sincroniza el tiempo del servidor y mostrará el tiempo que ya ha transcurrido, no el tiempo desde que él se conectó.
