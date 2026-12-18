# Sensores del móvil — Control de un personaje con brújula, acelerómetro y GPS

Asignatura: Interfaces Inteligentes — Curso 2026/27

Érika Crespo Molero

alu0101639185@ull.edu.es

## Hitos

En esta práctica he usado los sensores del móvil con el nuevo **Input System** de Unity (6000.6) y la clase clásica `Input` para la brújula y el GPS. He aprendido que los sensores son `InputDevice` deshabilitados por defecto, así que hay que activarlos con `InputSystem.EnableDevice()` antes de leerlos, y desactivarlos con `InputSystem.DisableDevice()` al terminar. He hecho una escena que muestra **en la UI los valores de todos los sensores** disponibles en el móvil (acelerómetro, giroscopio, gravedad, actitud, aceleración lineal, campo magnético, GPS y brújula) y una segunda aplicación en la que un **personaje** (un lobo del paquete *Supercyan Character Pack Animal People*) se controla únicamente con el móvil: mira siempre al norte con la brújula, se desplaza según la inclinación del dispositivo, se detiene y muere si el móvil sale de una zona definida por GPS, ataca al tocar la pantalla y salta cuando se da un golpe brusco hacia arriba.

Está pensada para ejecutarse en un iPhone, en orientación horizontal izquierda (`ScreenOrientation.LandscapeLeft`). Para poder compilar para iOS tuve que rellenar el campo **Location Usage Description** en *Player Settings*, ya que sin él Unity cancela el build al detectar el uso de `LocationService`.

## Ejercicios

**Personaje moviéndose con la inclinación del móvil**

![movimiento](gifs/movimiento.gif)

**Personaje fuera de rango: se detiene y, pasados unos segundos, "muere" (saluda)**

![fuera de rango](gifs/fuera-de-rango.gif)

**Personaje atacando y saltando**
![fuera de rango](gifs/salto-ataque.gif)

### Lectura de sensores en la UI
El script `SensorReaderUI.cs` recorre `InputSystem.devices`, habilita cada `Sensor` encontrado y escribe sus valores en un `TextMeshPro` de un `Canvas`. También se inicia el GPS (`Input.location.Start()`) y la brújula (`Input.compass.enabled = true`) para mostrar la latitud, la longitud y el `trueHeading`. Los sensores que no existen en el dispositivo (por ejemplo los exclusivos de Android, como luz, presión o contador de pasos) simplemente no aparecen.

**Medidas de los sensores**

| Sensor | Prueba 1 (móvil algo inclinado, fuera de rango) | Prueba 2 (móvil casi plano, dentro de rango) |
|---|---|---|
| Accelerometer (x, y, z) | (0.04, -0.16, -0.98) | (0.04, -0.03, -1.00) |
| Gyroscope | (0.03, 0.00, -0.01) | (0.74, 0.08, -0.06) |
| Gravity | (0.04, -0.15, -0.99) | (0.03, -0.06, -1.00) |
| Attitude (x, y, z, w) | (-0.07, 0.04, 0.66, -0.74) | (-0.03, 0.01, 0.72, -0.69) |
| Linear Accel | (0.00, -0.01, 0.00) | (0.01, 0.03, 0.00) |
| Steps | 0 | 0 |
| GPS (lat, lon) | 28.468800, -16.262140 | 28.468800, -16.262140 |
| Brújula (`trueHeading`) | 143.8° | 195.0° |

### Mirar siempre al norte
En `UpdateNorthOrientation()` se lee `Input.compass.trueHeading` (activando antes el servicio de localización y `Input.compass.enabled = true`) y se calcula la rotación objetivo `Quaternion.Euler(0, -heading, 0)`. El personaje gira hacia ella con `Quaternion.Slerp`, de forma que el giro es suave y no a saltos aunque el usuario dé vueltas sobre sí mismo. La pantalla se fuerza a `LandscapeLeft` en `Awake()`. Mientras el personaje solo se reorienta sin desplazarse, se queda en **Idle**.

### Desplazamiento por inclinación (acelerómetro)
El movimiento usa el vector de gravedad del acelerómetro, filtrado con un paso bajo para evitar el temblor. Se calculan dos ángulos de inclinación: adelante/atrás (con la componente `z` del sensor **invertida**, porque los ejes del sensor son los del dispositivo y no los del personaje) y lateral (componente `x`). La velocidad es **proporcional a la inclinación**: a 30° (configurable en `Max Tilt Degrees`) se alcanza la velocidad máxima. El personaje se mueve en `Space.Self`, así que, como siempre mira al norte, adelante es el norte y los laterales son desplazamientos sin dejar de mirar al norte.

Se define una **zona muerta** (`|valor| < 0,1` sobre la inclinación normalizada) para que las pequeñas vibraciones no muevan al personaje. En una primera versión, usar el valor bruto del acelerómetro hacía que el personaje saliera corriendo siempre, porque al sujetar el móvil en la mano ya hay una inclinación mayor que la zona muerta. Lo solucioné con una **calibración**: al arrancar la app, la posición en la que se sostiene el móvil se toma como "plano", y la inclinación se mide respecto a ella. Tocando con dos dedos se puede recalibrar.

### Rango GPS, Idle y Death
Con `Input.location.lastData` se obtienen la latitud y la longitud y se comparan con un rango válido (latitud mín./máx. y longitud mín./máx.). Si el móvil sale del rango, se ignoran el acelerómetro y las acciones, y el personaje pasa a **Idle**. Si permanece fuera más de `Max Out Of Bounds Seconds` (5 s), se reproduce **Death**. Al volver al rango, el personaje se reinicia en Idle.

Para poder probarlo en cualquier sitio, el script tiene la opción `Range Around Start Position`: el rango se centra en la posición en la que se abre la app y su tamaño se regula con `Start Range Degrees` (0,0005° ≈ 55 m; 0,00001° ≈ 1 m). Si se desmarca, se usan los límites fijos configurados en el Inspector (la zona de la ESIT).

> **Nota sobre la animación de muerte:** el paquete de personajes que he usado no incluye ninguna animación de muerte (tampoco de ataque ni de carrera lateral). Como sustituto de **Death** uso la animación de **saludar** (`wave`), que es la que tenía el personaje y no se usaba en otra parte.

### Attack y Jump
Ambas son acciones de un solo disparo, implementadas con parámetros `Trigger` en el Animator, y al terminar vuelven al estado de movimiento.

- **Attack**: se activa al tocar la pantalla (`Touchscreen.current.primaryTouch`). Como el pack no tiene animación de ataque, uso `pickup`.
- **Jump**: se detecta un pico brusco de aceleración en el eje vertical (un "golpe" hacia arriba con el móvil), restando la componente lenta (la gravedad) a la lectura del acelerómetro. El umbral es configurable (`Jump Threshold`) y hay un tiempo de espera entre saltos (`Jump Cooldown`).

### Animaciones según la inclinación
Creé un Animator propio (`MobileCharacter.controller`) mediante un script de editor (*Tools → Práctica → Crear Animator del personaje*). Un parámetro entero `Direction` decide el estado de movimiento; `Attack` y `Jump` son triggers e `IsDead` es un booleano. Como el pack solo trae algunas animaciones, algunos estados reutilizan clips:

| Inclinación del dispositivo | Estado | Animación usada |
|---|---|---|
| Plano, dentro de la zona muerta | Idle | `idle` |
| Hacia delante | RunForward | `run` |
| Hacia atrás | RunBackward | `backwards-run` |
| Hacia la izquierda | RunLeft | `walk` |
| Hacia la derecha | RunRight | `walk` (espejada) |
| Adelante + izquierda | RunForwardLeft | `run` |
| Adelante + derecha | RunForwardRight | `run` (espejada) |
| Fuera de rango más de 5 s | Death | `wave` (saludar) |

Para depurar, la app muestra en pantalla (centrado arriba, sobre un fondo oscuro) el estado actual, los valores de inclinación, la brújula, el estado y las coordenadas del GPS y el contador de tiempo fuera de rango.

