using System;
using UnityEngine.UI;
using Unity.VisualScripting;
using UnityEngine;
using TMPro;

public class ButtonSpawner : MonoBehaviour
{
    [SerializeField] private Button buttonPrefab;
    [SerializeField] private Transform buttonList;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        if (SongScanning.allSongs == null)
        {
            UnityEngine.Debug.LogWarning("SongScanning.allSongs is null; no song buttons spawned");
            return;
        }

        foreach (SongScanning.SongInfo song in SongScanning.allSongs)
        {
            Button button = Instantiate(buttonPrefab, buttonList);
            button.GetComponentInChildren<TMP_Text>().text = song.displayName;
        }
    }
}
