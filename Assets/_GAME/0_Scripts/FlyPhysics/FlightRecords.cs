using System;
using System.Collections.Generic;
using UnityEngine;

internal static class FlightRecords
{
    [Serializable]
    internal sealed class Entry
    {
        public string DroneName;
        public int Milliseconds;
    }

    [Serializable]
    private sealed class Board
    {
        public List<Entry> Entries = new();
    }

    public static Entry[] Save(string missionId, string droneName, float seconds, out Entry result)
    {
        const int capacity = 5;
        string key = "Flight.Records." + missionId;
        var board = new Board();
        if (PlayerPrefs.HasKey(key))
        {
            try { board = JsonUtility.FromJson<Board>(PlayerPrefs.GetString(key)) ?? board; }
            catch (ArgumentException) { }
        }
        var entries = board.Entries ??= new List<Entry>();
        entries.RemoveAll(entry => entry == null || entry.Milliseconds <= 0);
        result = new Entry
        {
            DroneName = string.IsNullOrWhiteSpace(droneName) ? "Дрон без имени" : droneName,
            Milliseconds = Mathf.Max(1, Mathf.RoundToInt(seconds * 1000f))
        };
        int resultTime = result.Milliseconds;
        int index = entries.FindIndex(entry => entry.Milliseconds > resultTime);
        entries.Insert(index < 0 ? entries.Count : index, result);
        if (entries.Count > capacity) entries.RemoveRange(capacity, entries.Count - capacity);
        PlayerPrefs.SetString(key, JsonUtility.ToJson(board));
        PlayerPrefs.Save();
        return entries.ToArray();
    }
}
