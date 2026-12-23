using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Сервис истории Снапшотов. todo Отмена повтор действия через загрузку сцены целиком.  Возможнопотом стоит переделать на стэк команд для оптиимизации
/// </summary>
public class UndoRedoService
{
    private readonly List<AssemblySaveData> _history = new();
    private int _currentIndex = -1;

    private readonly Func<AssemblySaveData> _capture;
    private readonly Func<AssemblySaveData, Task> _restore;

    private bool _isRestoring;

    private const int MaxHistory = 20;

    public UndoRedoService(
        Func<AssemblySaveData> capture,
        Func<AssemblySaveData, Task> restore)
    {
        _capture = capture ?? throw new ArgumentNullException(nameof(capture));
        _restore = restore ?? throw new ArgumentNullException(nameof(restore));
    }

    // =========================
    // INIT
    // =========================
    public void Initialize()
    {
        _history.Clear();
        _currentIndex = -1;

        Record(); // сохраняем начальное состояние
    }

    // =========================
    // RECORD
    // =========================
    public void Record()
    {

        if (_isRestoring)
            return;

        var snapshot = Clone(_capture());
        Debug.Log($"zzzzzzzzzzzRecord _capture {_capture != null}");

        // если мы сделали undo и потом новое действие → обрезаем redo
        if (_currentIndex < _history.Count - 1)
        {
            _history.RemoveRange(_currentIndex + 1, _history.Count - _currentIndex - 1);
        }

        Debug.Log($"zzzzzzzzRecord _history {_history != null}");
        _history.Add(snapshot);
        _currentIndex++;

        // ограничение истории
        if (_history.Count > MaxHistory)
        {
            Debug.Log($"zzzzzzzzz_history.Count > MaxHistory {this}");
            _history.RemoveAt(0);
            _currentIndex--;
        }

        Debug.Log($"Record Finished {this}");
    }

    // =========================
    // UNDO
    // =========================
    public void Undo()
    {
        if (CanUndo) RestoreAt(_currentIndex - 1);
    }

    // =========================
    // REDO
    // =========================
    public void Redo()
    {
        if (CanRedo) RestoreAt(_currentIndex + 1);
    }

    private async void RestoreAt(int index)
    {
        _isRestoring = true;
        try
        {
            await _restore(Clone(_history[index]));
            _currentIndex = index;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            _isRestoring = false;
        }
    }

    // =========================
    // HELPERS
    // =========================
    public bool CanUndo => !_isRestoring && _currentIndex > 0;
    public bool CanRedo => !_isRestoring && _currentIndex < _history.Count - 1;

    private AssemblySaveData Clone(AssemblySaveData data)
    {


        var json = JsonUtility.ToJson(data);
        return JsonUtility.FromJson<AssemblySaveData>(json);
    }
}
