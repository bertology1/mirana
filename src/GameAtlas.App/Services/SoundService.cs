using System.Diagnostics;
using GameAtlas.Core.Models;
using Windows.Media.Audio;
using Windows.Media.Render;
using Windows.Storage;

namespace GameAtlas.App.Services;

public enum UiSound { Move, Bump, Confirm, Back, Page, Open, Launch, Startup }

/// <summary>
/// Low-latency UI sounds through an AudioGraph with every sound preloaded.
/// Power: the graph (and with it the audio device) only exists while GameAtlas is the foreground
/// window; it is disposed as soon as a game or anything else takes focus.
/// </summary>
public sealed class SoundService
{
    /// <summary>Holding the D-pad repeats every ~90 ms; ticks closer together than this are skipped.</summary>
    private const long MinGapMs = 60;

    private readonly Dictionary<UiSound, AudioFileInputNode> _nodes = [];
    private readonly Dictionary<UiSound, long> _lastPlayed = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private AudioGraph? _graph;
    private Task? _opening;
    private bool _active;
    private SoundSettings _settings = new();

    public void Configure(SoundSettings settings)
    {
        _settings = settings;
        if (!settings.Enabled) Close();
        else if (_active) _ = OpenAsync();
        foreach (var node in _nodes.Values) node.OutgoingGain = settings.Volume;
    }

    /// <summary>Call when GameAtlas gains or loses the foreground.</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (active && _settings.Enabled) _ = OpenAsync();
        else if (!active) Close();
    }

    public void Play(UiSound sound)
    {
        if (!_settings.Enabled || !_active || _graph is null) return;
        if (!_nodes.TryGetValue(sound, out var node)) return;
        var now = _clock.ElapsedMilliseconds;
        // Rapid repeats restart the same voice instead of stacking copies.
        if (_lastPlayed.TryGetValue(sound, out var last) && now - last < MinGapMs) return;
        _lastPlayed[sound] = now;
        try
        {
            node.Stop();
            node.Seek(TimeSpan.Zero);
            node.Start();
        }
        catch (Exception) { /* device went away; the next activation reopens it */ }
    }

    /// <summary>Plays once the graph is ready (used at startup and for the launch sting).</summary>
    public async Task PlayWhenReadyAsync(UiSound sound)
    {
        if (!_settings.Enabled) return;
        if (_opening is { } opening) await opening;
        Play(sound);
    }

    private Task OpenAsync() => _graph is not null ? Task.CompletedTask : _opening ??= OpenCoreAsync();

    private async Task OpenCoreAsync()
    {
        try
        {
            var settings = new AudioGraphSettings(AudioRenderCategory.SoundEffects)
            {
                QuantumSizeSelectionMode = QuantumSizeSelectionMode.LowestLatency,
            };
            var created = await AudioGraph.CreateAsync(settings);
            if (created.Status != AudioGraphCreationStatus.Success) return;
            var graph = created.Graph;
            var output = await graph.CreateDeviceOutputNodeAsync();
            if (output.Status != AudioDeviceNodeCreationStatus.Success) { graph.Dispose(); return; }

            var folder = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            foreach (var sound in Enum.GetValues<UiSound>())
            {
                var file = await StorageFile.GetFileFromPathAsync(Path.Combine(folder, sound.ToString().ToLowerInvariant() + ".wav"));
                var input = await graph.CreateFileInputNodeAsync(file);
                if (input.Status != AudioFileNodeCreationStatus.Success) continue;
                var node = input.FileInputNode;
                node.Stop();
                node.OutgoingGain = _settings.Volume;
                node.AddOutgoingConnection(output.DeviceOutputNode);
                _nodes[sound] = node;
            }
            graph.Start();

            if (!_active || !_settings.Enabled) { DisposeGraph(graph); return; } // focus moved on while opening
            _graph = graph;
        }
        catch (Exception)
        {
            // No audio device, or sounds missing: stay silent.
        }
        finally
        {
            _opening = null;
        }
    }

    private void Close()
    {
        if (_graph is null) return;
        var graph = _graph;
        _graph = null;
        DisposeGraph(graph);
    }

    private void DisposeGraph(AudioGraph graph)
    {
        _nodes.Clear();
        try { graph.Stop(); } catch (Exception) { }
        graph.Dispose();
    }
}
