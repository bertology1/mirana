namespace GameAtlas.Core.FrameGen;

/// <summary>The game the widget is showing: from the library, matched to the running process (#168).</summary>
public sealed record WidgetGame(string Id, string Title, string? Store, string? ArtPath);

/// <summary>Builds the <see cref="WidgetView"/> the broker sends (#168, #169).</summary>
public static class WidgetViews
{
    public static WidgetView Build(WidgetMessage message, WidgetGame? game, WidgetModel? model, bool paused,
        string? note = null, string? toast = null)
    {
        var view = new WidgetView
        {
            State = message.State.ToString(),
            MessageTitle = message.State == WidgetState.Controls ? null : message.Title,
            MessageText = message.State == WidgetState.Controls ? null : message.Text,
            Action = message.Action == WidgetAction.None ? null : message.Action.ToString(),
            ActionLabel = message.ActionLabel,
            ActionButton = message.Button,
            ShowsControls = message.ShowsControls && model is not null,
            Progress = message.Progress,
            ActionStoreLogo = message.StoreLogo,
            GameTitle = game?.Title,
            GameStore = game?.Store,
            ArtPath = game?.ArtPath,
            Note = note,
            Toast = toast,
        };
        if (model is null || !view.ShowsControls) return view;
        return view with
        {
            Status = model.Status(paused),
            Chip = model.Chip.ToString(),
            ChipText = model.ChipText,
            FirstTimeNote = model.FirstTimeNote,
            HasChanges = model.HasChanges,
            ReadOnly = model.ReadOnly,
            Rows = model.Rows.Select(r => new WidgetRowView(r.Id, r.Kind.ToString(), r.Label, r.Value, r.Help, r.Dimmed,
                r.Choices, r.HoldToTurnOn, r.ReadOnly)).ToList(),
        };
    }

    /// <summary>A store id as the widget's logo key (lower case), or null.</summary>
    public static string? StoreLogo(string? store) => string.IsNullOrWhiteSpace(store) ? null : store.Trim().ToLowerInvariant();
}
