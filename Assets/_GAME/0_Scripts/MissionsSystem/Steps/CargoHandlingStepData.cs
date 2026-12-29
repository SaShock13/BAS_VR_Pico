using UnityEngine;

[CreateAssetMenu(menuName = "Mission System/Steps/Cargo Handling")]
public sealed class CargoHandlingStepData : MissionStepData
{
    [TextArea(6, 12)] public string Instructions;
    [TextArea(3, 5)] public string[] Pages;
    public override MissionStep CreateStep(SceneMissionBinder binder) => new CargoHandlingStep(this, binder.EventBus, binder.Cargo);
}

public sealed class CargoHandlingStep : MissionStep
{
    private readonly CargoHandlingStepData _data;
    private readonly IEventBus _events;
    private bool _active;
    private int _page;
    private readonly Cargo _cargo;
    public override string Description => _data.Instructions;
    public CargoHandlingStep(CargoHandlingStepData data, IEventBus events, Cargo cargo = null) { _data = data; _events = events; _cargo = cargo; }
    public override void Tick()
    {
        if (_cargo != null && _cargo.WasPickedUp) Complete();
    }
    public override void Enter()
    {
        _active = true;
        _page = 0;
        ShowPage();
    }
    private void ShowPage()
    {
        if (!_active) return;
        var pages = _data.Pages;
        if (pages == null || _page >= pages.Length) { Complete(); return; }
        // Queued after the briefing. Advance only after the instructions actually finish showing.
        _events?.Publish(new MissionCompletionFeedbackEvent(pages[_page], null, false, 10f,
            () => { if (_active) { _page++; ShowPage(); } }, () => { if (_active) Complete(); },
            Context?.NotificationLifetime));
        if (_events == null) Complete();
    }
    public override void Exit() => _active = false;
}
