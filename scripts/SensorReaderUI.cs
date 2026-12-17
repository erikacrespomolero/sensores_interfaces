using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro; // Si usas Text clásico, cambia a UnityEngine.UI y Text

public class SensorReaderUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI sensorDisplayText;
    private StringBuilder sb = new StringBuilder();

    private void OnEnable()
    {
        // Recorremos todos los dispositivos detectados y habilitamos los sensores
        foreach (var device in InputSystem.devices)
        {
            if (device is Sensor sensor && !sensor.enabled)
            {
                InputSystem.EnableDevice(sensor);
            }
        }
        
        // También iniciamos GPS y Brújula clásica por si quieres mostrarlos
        Input.location.Start();
        Input.compass.enabled = true;
    }

    private void OnDisable()
    {
        foreach (var device in InputSystem.devices)
        {
            if (device is Sensor sensor && sensor.enabled)
            {
                InputSystem.DisableDevice(sensor);
            }
        }
        Input.location.Stop();
        Input.compass.enabled = false;
    }

    private void Update()
    {
        sb.Clear();
        sb.AppendLine("<b>LECTURA DE SENSORES</b>\n");

        if (Accelerometer.current != null && Accelerometer.current.enabled)
            sb.AppendLine($"<b>Accelerometer:</b> {Accelerometer.current.acceleration.ReadValue():F2}");

        if (UnityEngine.InputSystem.Gyroscope.current != null && UnityEngine.InputSystem.Gyroscope.current.enabled)
            sb.AppendLine($"<b>Gyroscope:</b> {UnityEngine.InputSystem.Gyroscope.current.angularVelocity.ReadValue():F2}");

        if (GravitySensor.current != null && GravitySensor.current.enabled)
            sb.AppendLine($"<b>Gravity:</b> {GravitySensor.current.gravity.ReadValue():F2}");

        if (AttitudeSensor.current != null && AttitudeSensor.current.enabled)
            sb.AppendLine($"<b>Attitude:</b> {AttitudeSensor.current.attitude.ReadValue():F2}");

        if (LinearAccelerationSensor.current != null && LinearAccelerationSensor.current.enabled)
            sb.AppendLine($"<b>Linear Accel:</b> {LinearAccelerationSensor.current.acceleration.ReadValue():F2}");

        if (MagneticFieldSensor.current != null && MagneticFieldSensor.current.enabled)
            sb.AppendLine($"<b>Magnetic Field (uT):</b> {MagneticFieldSensor.current.magneticField.ReadValue():F2}");

        if (LightSensor.current != null && LightSensor.current.enabled)
            sb.AppendLine($"<b>Light (lux):</b> {LightSensor.current.lightLevel.ReadValue():F1}");

        if (PressureSensor.current != null && PressureSensor.current.enabled)
            sb.AppendLine($"<b>Pressure (hPa):</b> {PressureSensor.current.atmosphericPressure.ReadValue():F1}");

        if (ProximitySensor.current != null && ProximitySensor.current.enabled)
            sb.AppendLine($"<b>Proximity (cm):</b> {ProximitySensor.current.distance.ReadValue():F1}");

        if (HumiditySensor.current != null && HumiditySensor.current.enabled)
            sb.AppendLine($"<b>Humidity (%):</b> {HumiditySensor.current.relativeHumidity.ReadValue():F1}");

        if (AmbientTemperatureSensor.current != null && AmbientTemperatureSensor.current.enabled)
            sb.AppendLine($"<b>Temp (°C):</b> {AmbientTemperatureSensor.current.ambientTemperature.ReadValue():F1}");

        if (StepCounter.current != null && StepCounter.current.enabled)
            sb.AppendLine($"<b>Steps:</b> {StepCounter.current.stepCounter.ReadValue()}");

        // Extra: GPS y Brújula
        if (Input.location.status == LocationServiceStatus.Running)
            sb.AppendLine($"\n<b>GPS:</b> Lat {Input.location.lastData.latitude:F6}, Lon {Input.location.lastData.longitude:F6}");
        
        if (Input.compass.enabled)
            sb.AppendLine($"<b>Brújula (TrueHeading):</b> {Input.compass.trueHeading:F1}°");

        sensorDisplayText.text = sb.ToString();
    }
}