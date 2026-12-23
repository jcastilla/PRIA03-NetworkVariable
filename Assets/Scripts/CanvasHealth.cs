using UnityEngine;

// Este componente se encarga de hacer que un Canvas en el mundo 3D
// siempre mire hacia una cámara concreta (efecto billboard).
// Es típico en barras de vida, nombres de jugador o indicadores flotantes.
public class CanvasHealth : MonoBehaviour
{
    // Referencia a la cámara hacia la que el canvas debe orientarse.
    // Se marca como SerializeField para poder asignarla desde el Inspector
    // sin hacerla pública en la API del componente.
    [SerializeField] private Camera targetCamera;

    private void Awake()
    {
        // Awake se ejecuta cuando el objeto se instancia, antes del primer frame.
        // Aquí se asegura que existe una cámara válida.
        // Si el diseñador no ha asignado una manualmente, se usa Camera.main.
        // Camera.main busca la cámara con el tag "MainCamera".
        if (targetCamera == null)
            targetCamera = Camera.main;
    }

    private void LateUpdate()
    {
        // LateUpdate se ejecuta después de todos los Update del frame.
        // Es el momento adecuado para ajustar orientaciones visuales,
        // ya que garantiza que la cámara ya se ha movido ese frame.

        // Si por alguna razón no existe cámara, se evita ejecutar lógica.
        if (targetCamera == null) return;

        // Hace que el transform del canvas mire hacia la posición de la cámara.
        // Esto calcula automáticamente la rotación necesaria.
        transform.LookAt(targetCamera.transform);

        // LookAt orienta el eje Z positivo hacia el objetivo.
        // En muchos Canvas en modo World Space, el texto queda invertido.
        // Se corrige rotando 180 grados en el eje Y.
        transform.Rotate(0f, 180f, 0f);
    }
}