using Unity.Netcode;
using UnityEngine;
using TMPro;

public class MatchTimer : MonoBehaviour
{
    [SerializeField] private TMP_Text timeText;
    private NetworkManager nm;

    private void Start()
    {
        nm = NetworkManager.Singleton;
        UpdateTimeText(0);
    }

    private void Update()
    {
        if (nm == null || !nm.IsListening) return;

        UpdateTimeText(nm.ServerTime.Time);
    }

    private void UpdateTimeText(double elapsedSeconds)
    {
        if (timeText == null) return;

        long totalSeconds = (long)elapsedSeconds;
        long minutes = totalSeconds / 60;
        long seconds = totalSeconds % 60;

        timeText.text = $"{minutes:00}:{seconds:00}";
    }
}
