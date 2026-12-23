using UnityEngine;

// Contenedor de puntos de aparición en escena.
// Se utiliza como fuente de posiciones/rotaciones válidas para spawn de jugadores.
public class SpawnPoints : MonoBehaviour
{
    // Lista de transforms que representan los puntos de spawn.
    // Se asignan normalmente desde el Inspector arrastrando objetos vacíos (empty GameObjects)
    // colocados en la escena con la orientación deseada.
    public Transform[] points;

    public Transform GetPoint(int index)
    {
        // Validación defensiva: si no hay array o está vacío, no se puede devolver nada.
        // Esto evita NullReference en quien llama.
        if (points == null || points.Length == 0) return null;

        // Normalización del índice:
        // - Mathf.Abs evita índices negativos.
        // - El módulo (%) garantiza que el índice siempre esté dentro del rango del array.
        // Este patrón permite mapear cualquier entero a un punto válido sin lanzar excepción.
        index = Mathf.Abs(index) % points.Length;

        return points[index];
    }
}