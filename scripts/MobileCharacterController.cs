using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Personaje controlado con los sensores del móvil (práctica Interfaces Inteligentes).
///  - Mira siempre al norte (brújula + Quaternion.Slerp).
///  - Se desplaza con velocidad proporcional a la inclinación (acelerómetro), con zona muerta.
///  - Se detiene fuera de un rango de latitud/longitud; si sigue fuera X segundos -> Death.
///  - Attack al tocar la pantalla, Jump con un golpe vertical brusco del móvil.
///
/// Necesita el Animator generado con  Tools > Práctica > Crear Animator del personaje.
/// </summary>
[RequireComponent(typeof(Animator))]
public class MobileCharacterController : MonoBehaviour
{
    // Valores del parámetro "Direction" del Animator
    public const int DIR_IDLE = 0;
    public const int DIR_FORWARD = 1;
    public const int DIR_BACKWARD = 2;
    public const int DIR_LEFT = 3;
    public const int DIR_RIGHT = 4;
    public const int DIR_FORWARD_LEFT = 5;
    public const int DIR_FORWARD_RIGHT = 6;

    [Header("Movimiento (acelerómetro)")]
    [Tooltip("Velocidad máxima (m/s) con la inclinación máxima")]
    [SerializeField] private float moveSpeed = 3f;
    [Tooltip("Grados de inclinación respecto a la posición neutra que dan la velocidad máxima")]
    [SerializeField] private float maxTiltDegrees = 30f;
    [Tooltip("Zona muerta sobre la inclinación normalizada (-1..1). |valor| < deadZone => 0")]
    [SerializeField] private float deadZone = 0.1f;
    [Tooltip("Suavizado del acelerómetro (filtro paso bajo). Más alto = responde antes pero tiembla más")]
    [SerializeField] private float accelSmoothing = 8f;

    [Header("Brújula")]
    [SerializeField] private float rotationSmoothness = 5f;

    [Header("Salto (golpe vertical)")]
    [Tooltip("Pico de aceleración vertical (en g, sin la gravedad) a partir del cual se salta")]
    [SerializeField] private float jumpThreshold = 1.0f;
    [SerializeField] private float jumpCooldown = 0.8f;

    [Header("Rango GPS")]
    [Tooltip("Si está activo, el rango se centra en la posición donde arranca la app (útil para probar en casa). " +
             "Desactívalo para usar los límites fijos de abajo (p.ej. la ESIT).")]
    [SerializeField] private bool rangeAroundStartPosition = true;
    [Tooltip("Margen en grados alrededor de la posición inicial (0.0005º ≈ 55 m)")]
    [SerializeField] private double startRangeDegrees = 0.0005;
    [SerializeField] private double minLatitude = 28.4810;
    [SerializeField] private double maxLatitude = 28.4840;
    [SerializeField] private double minLongitude = -16.3230;
    [SerializeField] private double maxLongitude = -16.3200;
    [Tooltip("Segundos fuera del rango antes de reproducir Death")]
    [SerializeField] private float maxOutOfBoundsSeconds = 5f;

    [Header("Depuración")]
    [SerializeField] private bool showDebug = true;

    private Animator animator;

    // Acelerómetro
    private Vector3 gravity;            // lectura filtrada (≈ dirección de la gravedad)
    private bool hasGravity;
    private float neutralPitch, neutralRoll;
    private bool calibrated;
    private float moveX, moveZ;         // -1..1 tras zona muerta
    private float verticalPeak;
    private float lastJumpTime = -10f;

    // GPS
    private bool gpsReady;
    private bool outOfRange;
    private float outOfBoundsTimer;
    private bool isDead;
    private int currentDirection;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        animator.applyRootMotion = false;
        // Horizontal izquierda: el lado que era la izquierda en vertical queda abajo
        Screen.orientation = ScreenOrientation.LandscapeLeft;
    }

    private IEnumerator Start()
    {
        if (Accelerometer.current != null) InputSystem.EnableDevice(Accelerometer.current);

        // Brújula (necesita el servicio de localización arrancado)
        Input.compass.enabled = true;

        // Calibrar la posición neutra en cuanto llegan datos del acelerómetro
        StartCoroutine(CalibrateAfterDelay(0.6f));

#if UNITY_ANDROID
        if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.FineLocation))
        {
            UnityEngine.Android.Permission.RequestUserPermission(UnityEngine.Android.Permission.FineLocation);
            yield return new WaitForSeconds(1f);
        }
#endif
        // En iOS, Start() es lo que muestra el diálogo de permiso, así que no se mira isEnabledByUser antes
        Input.location.Start(1f, 0.5f);
        int maxWait = 20;
        while (Input.location.status == LocationServiceStatus.Initializing && maxWait > 0)
        {
            yield return new WaitForSeconds(1f);
            maxWait--;
        }

        if (Input.location.status == LocationServiceStatus.Running)
        {
            // Esperar a tener una lectura real (en iOS la primera puede venir a 0,0)
            float t = 0f;
            while (Input.location.lastData.timestamp <= 0 && t < 5f) { t += 0.25f; yield return new WaitForSeconds(0.25f); }

            if (rangeAroundStartPosition)
            {
                LocationInfo d = Input.location.lastData;
                minLatitude = d.latitude - startRangeDegrees;
                maxLatitude = d.latitude + startRangeDegrees;
                minLongitude = d.longitude - startRangeDegrees;
                maxLongitude = d.longitude + startRangeDegrees;
            }
            gpsReady = true;
        }
    }

    private IEnumerator CalibrateAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        Calibrate();
    }

    /// <summary>Toma la inclinación actual del móvil como "plano" (Idle).</summary>
    public void Calibrate()
    {
        if (!hasGravity) return;
        ComputeTilt(gravity, out neutralPitch, out neutralRoll);
        calibrated = true;
    }

    private void OnDestroy()
    {
        if (Accelerometer.current != null) InputSystem.DisableDevice(Accelerometer.current);
        Input.location.Stop();
        Input.compass.enabled = false;
    }

    private void Update()
    {
        ReadAccelerometer();

        // Dos dedos a la vez = recalibrar la posición neutra
        if (Touchscreen.current != null && Touchscreen.current.touches.Count > 1 &&
            Touchscreen.current.touches[1].press.wasPressedThisFrame)
        {
            Calibrate();
        }

        // 1. Rango GPS
        outOfRange = gpsReady && !InsideGpsRange();
        if (outOfRange)
        {
            HandleOutOfRange();
            return; // se ignora el acelerómetro y las acciones
        }
        if (isDead || outOfBoundsTimer > 0f)
        {
            // Vuelve al rango: reinicia en Idle
            isDead = false;
            outOfBoundsTimer = 0f;
            animator.SetBool("IsDead", false);
        }

        // 2. Mirar al norte
        UpdateNorthOrientation();

        // 3. Moverse según la inclinación
        UpdateMovement();

        // 4. Attack / Jump
        UpdateActions();
    }

    // ---------------------------------------------------------------- Sensores

    private void ReadAccelerometer()
    {
        if (Accelerometer.current == null) return;
        Vector3 raw = Accelerometer.current.acceleration.ReadValue();
        if (raw.sqrMagnitude < 0.01f) return; // todavía sin datos

        if (!hasGravity) { gravity = raw; hasGravity = true; }

        // Paso bajo: "gravity" es la parte lenta (inclinación); raw - gravity es la parte brusca (golpes)
        Vector3 linear = raw - gravity;
        verticalPeak = Mathf.Abs(Vector3.Dot(linear, gravity.normalized));
        gravity = Vector3.Lerp(gravity, raw, 1f - Mathf.Exp(-accelSmoothing * Time.deltaTime));
    }

    /// <summary>
    /// Ángulos de inclinación a partir del vector gravedad del acelerómetro (ejes de pantalla,
    /// Unity ya los reorienta para LandscapeLeft).
    /// pitch: giro adelante/atrás. Se usa la componente z del sensor invertida (-z), porque el eje z
    ///        del sensor sale de la pantalla hacia el usuario, al revés que el "adelante" del personaje.
    /// roll : giro lateral (componente x).
    /// </summary>
    private static void ComputeTilt(Vector3 g, out float pitch, out float roll)
    {
        g.Normalize();
        pitch = Mathf.Atan2(g.y, -g.z) * Mathf.Rad2Deg;
        roll = Mathf.Asin(Mathf.Clamp(g.x, -1f, 1f)) * Mathf.Rad2Deg;
    }

    // ---------------------------------------------------------------- Lógica

    private bool InsideGpsRange()
    {
        LocationInfo d = Input.location.lastData;
        return d.latitude >= minLatitude && d.latitude <= maxLatitude &&
               d.longitude >= minLongitude && d.longitude <= maxLongitude;
    }

    private void HandleOutOfRange()
    {
        moveX = moveZ = 0f;
        SetDirection(DIR_IDLE);

        outOfBoundsTimer += Time.deltaTime;
        if (!isDead && outOfBoundsTimer >= maxOutOfBoundsSeconds)
        {
            isDead = true;
            animator.SetBool("IsDead", true);
        }
    }

    private void UpdateNorthOrientation()
    {
        if (!Input.compass.enabled) return;
        // Si el usuario mira con el móvil hacia "heading" grados, el norte está a -heading respecto a él
        float heading = Input.compass.trueHeading;
        Quaternion target = Quaternion.Euler(0f, -heading, 0f);
        transform.rotation = Quaternion.Slerp(transform.rotation, target, Time.deltaTime * rotationSmoothness);
    }

    private void UpdateMovement()
    {
        if (!hasGravity || !calibrated) { SetDirection(DIR_IDLE); return; }

        ComputeTilt(gravity, out float pitch, out float roll);
        float z = Mathf.Clamp(Mathf.DeltaAngle(neutralPitch, pitch) / maxTiltDegrees, -1f, 1f);
        float x = Mathf.Clamp(Mathf.DeltaAngle(neutralRoll, roll) / maxTiltDegrees, -1f, 1f);

        // Zona muerta
        moveZ = Mathf.Abs(z) < deadZone ? 0f : z;
        moveX = Mathf.Abs(x) < deadZone ? 0f : x;

        // Velocidad proporcional a la inclinación. Space.Self: como el personaje mira al norte,
        // adelante = norte y los laterales son desplazamientos sin girarse.
        Vector3 dir = new Vector3(moveX, 0f, moveZ);
        if (dir.sqrMagnitude > 1f) dir.Normalize();
        transform.Translate(dir * moveSpeed * Time.deltaTime, Space.Self);

        SetDirection(DirectionFrom(moveX, moveZ));
    }

    private static int DirectionFrom(float x, float z)
    {
        bool fwd = z > 0f, back = z < 0f, left = x < 0f, right = x > 0f;
        if (fwd && left) return DIR_FORWARD_LEFT;
        if (fwd && right) return DIR_FORWARD_RIGHT;
        if (fwd) return DIR_FORWARD;
        if (back) return DIR_BACKWARD;   // atrás + lado no tiene animación propia en la tabla
        if (left) return DIR_LEFT;
        if (right) return DIR_RIGHT;
        return DIR_IDLE;
    }

    private void SetDirection(int d)
    {
        currentDirection = d;
        animator.SetInteger("Direction", d);
    }

    private void UpdateActions()
    {
        // Attack: tocar la pantalla (un dedo)
        var ts = Touchscreen.current;
        bool secondFinger = ts != null && ts.touches.Count > 1 && ts.touches[1].press.isPressed;
        if (ts != null && ts.primaryTouch.press.wasPressedThisFrame && !secondFinger)
        {
            animator.SetTrigger("Attack");
        }

        // Jump: pico brusco en el eje vertical
        if (Time.time - lastJumpTime > jumpCooldown && verticalPeak > jumpThreshold)
        {
            animator.SetTrigger("Jump");
            lastJumpTime = Time.time;
        }
    }

    // ---------------------------------------------------------------- Depuración

    private static readonly string[] DirNames =
        { "Idle", "RunForward", "RunBackward", "RunLeft", "RunRight", "RunForwardLeft", "RunForwardRight" };

    private void OnGUI()
    {
        if (!showDebug) return;
        float s = Screen.height / 720f;
        GUIStyle st = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s) };
        st.normal.textColor = Color.yellow;

        LocationInfo d = Input.location.lastData;
        string txt =
            $"Estado: {(isDead ? "Death" : DirNames[currentDirection])}\n" +
            $"moveX {moveX:F2}  moveZ {moveZ:F2}  pico vertical {verticalPeak:F2}g\n" +
            $"Brújula {Input.compass.trueHeading:F0}º\n" +
            $"GPS {Input.location.status}  {d.latitude:F6}, {d.longitude:F6}\n" +
            $"Rango lat [{minLatitude:F5}, {maxLatitude:F5}] lon [{minLongitude:F5}, {maxLongitude:F5}]\n" +
            $"{(outOfRange ? $"FUERA DE RANGO {outOfBoundsTimer:F1}s" : "Dentro del rango")}\n" +
            "Toca con 2 dedos para recalibrar la posición neutra";
        // Centrado horizontalmente, dentro de la zona segura (evita el notch) y con fondo oscuro
        st.alignment = TextAnchor.MiddleCenter;
        Vector2 size = st.CalcSize(new GUIContent(txt));
        size += new Vector2(30 * s, 20 * s);
        Rect safe = Screen.safeArea;
        float yTop = Screen.height - safe.yMax; // safeArea usa el origen abajo; GUI arriba
        Rect box = new Rect(safe.x + (safe.width - size.x) / 2f, yTop + 20 * s, size.x, size.y);

        Color prev = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(box, Texture2D.whiteTexture);
        GUI.color = prev;
        GUI.Label(box, txt, st);
    }
}
