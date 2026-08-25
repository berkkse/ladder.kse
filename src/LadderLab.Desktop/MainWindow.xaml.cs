using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LadderLab.Desktop;

public enum LadderElementKind
{
    NormallyOpenContact,
    NormallyClosedContact,
    TimerDoneNormallyOpenContact,
    TimerDoneNormallyClosedContact,
    LowLevelSensor,
    HighLevelSensor,
    TimerOnDelay,
    Coil,
    Led,
    Motor,
}

public sealed class LadderElement
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public LadderElementKind Kind { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public bool InputState { get; set; }
    public double PresetMilliseconds { get; set; } = 3000;
    public List<LadderBranch> ParallelBranches { get; set; } = [];
}

public sealed class TimerRuntimeState
{
    public bool Input { get; set; }
    public bool Done { get; set; }
    public double ElapsedMilliseconds { get; set; }
}

public sealed class LadderBranch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public List<LadderElement> Elements { get; set; } = [];
}

public sealed class LadderRung
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public List<LadderElement> Elements { get; set; } = [];
}

public sealed class LadderProject
{
    public string Title { get; set; } = "Untitled Ladder Project";
    public double TankLevel { get; set; }
    public double LowLevelThreshold { get; set; } = 20;
    public double HighLevelThreshold { get; set; } = 80;
    public List<LadderRung> Rungs { get; set; } = [];
}

public partial class MainWindow : Window
{
    private sealed record UndoSnapshot(
        string ProjectJson,
        Guid? SelectedRungId,
        Guid? SelectedElementId,
        bool IsDirty);

    private static readonly SolidColorBrush InkBrush = FrozenBrush(0x20, 0x26, 0x2B);
    private static readonly SolidColorBrush GreenBrush = FrozenBrush(0x1A, 0x7F, 0x45);
    private static readonly SolidColorBrush BrightGreenBrush = FrozenBrush(0x45, 0xA3, 0x68);
    private static readonly SolidColorBrush RedBrush = FrozenBrush(0xA4, 0x31, 0x31);
    private static readonly SolidColorBrush PaleRedBrush = FrozenBrush(0xF0, 0xE6, 0xE6);
    private static readonly SolidColorBrush OrangeBrush = FrozenBrush(0x35, 0x6F, 0x9F);
    private static readonly SolidColorBrush MutedBrush = FrozenBrush(0x62, 0x6A, 0x70);
    private static readonly SolidColorBrush LineBrush = FrozenBrush(0xA7, 0xAD, 0xB2);
    private static readonly SolidColorBrush CardBrush = FrozenBrush(0xF7, 0xF8, 0xF8);
    private static readonly SolidColorBrush ActiveCardBrush = FrozenBrush(0xE7, 0xF0, 0xEA);
    private static readonly SolidColorBrush SelectedCardBrush = FrozenBrush(0xE6, 0xEE, 0xF5);
    private static readonly SolidColorBrush WhiteBrush = FrozenBrush(0xFF, 0xFF, 0xFF);

    private static readonly JsonSerializerOptions ProjectJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private LadderProject _project = CreateStarterProject();
    private LadderRung? _selectedRung;
    private LadderElement? _selectedElement;
    private string? _currentProjectPath;
    private bool _isDirty = true;
    private bool _simulationRunning;
    private bool _animationPhase;
    private string _language = "en";
    private readonly DispatcherTimer _simulationTimer;
    private readonly Dictionary<string, bool> _outputStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _sensorStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _timerDoneStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TimerRuntimeState> _timerRuntimeStates = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<UndoSnapshot> _undoHistory = [];
    private DateTime _lastTimerUpdateUtc = DateTime.UtcNow;
    private int _animationTick;
    private bool _updatingTankLevelUi;

    public MainWindow()
    {
        InitializeComponent();
        _simulationTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _simulationTimer.Tick += (_, _) =>
        {
            if (!_simulationRunning)
            {
                return;
            }

            _animationTick++;
            if (_animationTick % 5 == 0)
            {
                _animationPhase = !_animationPhase;
            }
            UpdateSensorStates();
            RecalculateOutputStates();
            UpdateTimerStates();
            RecalculateOutputStates();
            RebuildRungs();
            RefreshSelectedLiveState();
            RebuildOutputMonitor();
            UpdateHeader();
        };
    }

    private static SolidColorBrush FrozenBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static T? FindVisualAncestor<T>(DependencyObject? source) where T : DependencyObject
    {
        var current = source;
        while (current is not null)
        {
            if (current is T match)
            {
                return match;
            }

            current = current is Visual
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return null;
    }

    private static string T(string key) => Application.Current.TryFindResource(key) as string ?? key;

    private static string TF(string key, params object[] arguments) =>
        string.Format(CultureInfo.CurrentCulture, T(key), arguments);

    private static LadderProject CreateStarterProject()
    {
        return new LadderProject
        {
            Rungs =
            [
                new LadderRung
                {
                    Elements =
                    [
                        new LadderElement
                        {
                            Kind = LadderElementKind.NormallyOpenContact,
                            Name = "START",
                            Address = "I0.0",
                        },
                        new LadderElement
                        {
                            Kind = LadderElementKind.Coil,
                            Name = "MOTOR",
                            Address = "Q0.0",
                        },
                    ],
                },
            ],
        };
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _selectedRung = _project.Rungs.FirstOrDefault();
        _selectedElement = _selectedRung?.Elements.FirstOrDefault();
        RefreshAll();
        Dispatcher.BeginInvoke(
            () => ToolboxScrollViewer.ScrollToTop(),
            DispatcherPriority.Loaded);
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || LanguageComboBox.SelectedItem is not ComboBoxItem item || item.Tag is not string language)
        {
            return;
        }

        ChangeLanguage(language);
    }

    private void ChangeLanguage(string language)
    {
        var normalized = language.Equals("tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";
        if (_language == normalized)
        {
            return;
        }

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var current = dictionaries.FirstOrDefault(dictionary =>
            dictionary.Source?.OriginalString.Contains("Resources/Strings.", StringComparison.OrdinalIgnoreCase) == true);
        var replacement = new ResourceDictionary
        {
            Source = new Uri($"Resources/Strings.{normalized}.xaml", UriKind.Relative),
        };

        if (current is null)
        {
            dictionaries.Insert(0, replacement);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(current)] = replacement;
        }

        _language = normalized;
        var culture = CultureInfo.GetCultureInfo(normalized == "tr" ? "tr-TR" : "en-US");
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;

        if (_currentProjectPath is null &&
            (_project.Title == "Untitled Ladder Project" || _project.Title == "Adsız Ladder Projesi"))
        {
            _project.Title = T("UntitledProject");
        }

        FooterStatusText.Text = T("LanguageChanged");
        RefreshAll();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z &&
            Keyboard.Modifiers.HasFlag(ModifierKeys.Control) &&
            e.OriginalSource is not TextBox)
        {
            UndoLastChange();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.S && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            SaveProject();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Delete && e.OriginalSource is not TextBox)
        {
            if (_selectedElement is not null)
            {
                DeleteSelectedElement();
            }
            else
            {
                DeleteSelectedRung();
            }
            e.Handled = true;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _simulationTimer.Stop();
        if (_isDirty && !ConfirmDiscardChanges(T("CloseQuestion")))
        {
            e.Cancel = true;
        }

        base.OnClosing(e);
    }

    private void RefreshAll()
    {
        if (SynchronizeMatchingSignalAddresses())
        {
            _isDirty = true;
            FooterStatusText.Text = T("SignalsLinkedStatus");
        }

        UpdateSensorStates();
        RecalculateOutputStates();
        UpdateTimerStates();
        RecalculateOutputStates();
        RebuildRungs();
        RefreshPropertiesPanel();
        RebuildOutputMonitor();
        UpdateGeneratedCode();
        RefreshTankLevelPanel();
        UpdateHeader();
    }

    private void UpdateSensorStates()
    {
        var sensors = EnumerateProjectElements().Where(element => IsSensorKind(element.Kind)).ToList();
        foreach (var sensor in sensors)
        {
            sensor.InputState = _simulationRunning && (sensor.Kind switch
            {
                LadderElementKind.LowLevelSensor => _project.TankLevel <= _project.LowLevelThreshold,
                LadderElementKind.HighLevelSensor => _project.TankLevel >= _project.HighLevelThreshold,
                _ => false,
            });
        }

        _sensorStates.Clear();
        foreach (var group in sensors.GroupBy(SignalKey, StringComparer.OrdinalIgnoreCase))
        {
            _sensorStates[group.Key] = group.Any(sensor => sensor.InputState);
        }
    }

    private void UpdateTimerStates()
    {
        var now = DateTime.UtcNow;
        var elapsedSinceLastUpdate = Math.Max(0, (now - _lastTimerUpdateUtc).TotalMilliseconds);
        _lastTimerUpdateUtc = now;

        var timers = EnumerateProjectElements()
            .Where(element => IsTimerKind(element.Kind))
            .GroupBy(SignalKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        var timerKeys = timers.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var staleKey in _timerRuntimeStates.Keys.Where(key => !timerKeys.Contains(key)).ToList())
        {
            _timerRuntimeStates.Remove(staleKey);
            _timerDoneStates.Remove(staleKey);
        }

        foreach (var timer in timers)
        {
            var key = SignalKey(timer);
            if (!_timerRuntimeStates.TryGetValue(key, out var runtime))
            {
                runtime = new TimerRuntimeState();
                _timerRuntimeStates[key] = runtime;
            }

            if (!_simulationRunning)
            {
                runtime.Input = false;
                runtime.Done = false;
                runtime.ElapsedMilliseconds = 0;
                _timerDoneStates[key] = false;
                continue;
            }

            var input = _project.Rungs.Any(rung =>
                EnumerateElements(rung).Any(element => IsTimerKind(element.Kind) && SameSignal(element, timer)) &&
                EvaluateRungWithState(rung, _outputStates, _sensorStates, _timerDoneStates));
            var preset = Math.Clamp(timer.PresetMilliseconds, 100, 3_600_000);

            runtime.Input = input;
            if (!input)
            {
                runtime.ElapsedMilliseconds = 0;
                runtime.Done = false;
            }
            else if (!runtime.Done)
            {
                runtime.ElapsedMilliseconds = Math.Min(preset, runtime.ElapsedMilliseconds + elapsedSinceLastUpdate);
                runtime.Done = runtime.ElapsedMilliseconds >= preset;
            }

            _timerDoneStates[key] = runtime.Done;
        }
    }

    private void RefreshTankLevelPanel()
    {
        _updatingTankLevelUi = true;
        TankLevelSlider.Value = _project.TankLevel;
        TankLevelBar.Value = _project.TankLevel;
        TankLevelText.Text = $"{_project.TankLevel:0}%";
        TankThresholdText.Text = TF("TankThresholds", _project.LowLevelThreshold, _project.HighLevelThreshold);
        TankLevelSlider.IsEnabled = _simulationRunning;
        _updatingTankLevelUi = false;
    }

    private bool SynchronizeMatchingSignalAddresses()
    {
        var providersByName = EnumerateProjectElements()
            .Where(element => (IsOutputKind(element.Kind) || IsTimerKind(element.Kind) || IsSensorKind(element.Kind)) &&
                              !string.IsNullOrWhiteSpace(element.Name))
            .OrderBy(element => IsOutputKind(element.Kind) ? 0 : IsTimerKind(element.Kind) ? 1 : 2)
            .GroupBy(element => element.Name.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        var changed = false;
        foreach (var contact in EnumerateProjectElements()
                     .Where(element => (IsManualContactKind(element.Kind) || IsTimerContactKind(element.Kind)) &&
                                       !string.IsNullOrWhiteSpace(element.Name)))
        {
            if (!providersByName.TryGetValue(contact.Name.Trim(), out var matchingProvider) ||
                (IsTimerContactKind(contact.Kind) && !IsTimerKind(matchingProvider.Kind)) ||
                SameSignal(contact, matchingProvider))
            {
                continue;
            }

            contact.Address = matchingProvider.Address.Trim().ToUpperInvariant();
            changed = true;
        }

        return changed;
    }

    private void RecalculateOutputStates()
    {
        var outputs = UniqueSignals(outputs: true);
        var outputKeys = outputs.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var staleKey in _outputStates.Keys.Where(key => !outputKeys.Contains(key)).ToList())
        {
            _outputStates.Remove(staleKey);
        }

        if (!_simulationRunning)
        {
            foreach (var key in outputKeys)
            {
                _outputStates[key] = false;
            }
            return;
        }

        foreach (var key in outputKeys)
        {
            _outputStates.TryAdd(key, false);
        }

        var state = new Dictionary<string, bool>(_outputStates, StringComparer.OrdinalIgnoreCase);
        var maxScans = Math.Max(2, outputKeys.Count + 1);
        for (var scan = 0; scan < maxScans; scan++)
        {
            var next = outputs.ToDictionary(
                SignalKey,
                output => _project.Rungs.Any(rung =>
                    EnumerateElements(rung).Any(item => IsOutputKind(item.Kind) && SameSignal(item, output)) &&
                    EvaluateRungWithState(rung, state, _sensorStates, _timerDoneStates)),
                StringComparer.OrdinalIgnoreCase);

            if (outputKeys.All(key => state.TryGetValue(key, out var oldValue) && oldValue == next[key]))
            {
                state = next;
                break;
            }

            state = next;
        }

        _outputStates.Clear();
        foreach (var pair in state)
        {
            _outputStates[pair.Key] = pair.Value;
        }
    }

    private void UpdateHeader()
    {
        ProjectTitleText.Text = _project.Title;
        DirtyStateText.Text = _isDirty ? T("UnsavedChanges") : T("Saved");
        DirtyStateText.Foreground = _isDirty ? OrangeBrush : MutedBrush;

        var elementCount = _project.Rungs.Sum(rung => EnumerateElements(rung).Count());
        ScanStatusText.Text = TF("ScanSummary", _project.Rungs.Count, elementCount);
        SimulationStatusText.Text = _simulationRunning ? T("SimRunning") : T("SimStopped");
        SimulationStatusText.Foreground = _simulationRunning ? GreenBrush : MutedBrush;
        SimulationStatusDot.Fill = _simulationRunning ? BrightGreenBrush : MutedBrush;
        SimulationToggleButton.Content = _simulationRunning ? T("SimStopButton") : T("SimStartButton");
        SimulationToggleButton.Background = _simulationRunning ? PaleRedBrush : CardBrush;
        SimulationToggleButton.Foreground = _simulationRunning ? RedBrush : InkBrush;
        SimulationToggleButton.BorderBrush = _simulationRunning ? RedBrush : LineBrush;
        var selectedIndex = _selectedRung is null ? -1 : _project.Rungs.IndexOf(_selectedRung);
        SelectedRungText.Text = selectedIndex >= 0
            ? TF("SelectedRung", selectedIndex + 1)
            : T("NoRungSelected");
        UndoButton.IsEnabled = _undoHistory.Count > 0;
    }

    private void MarkDirty(string status)
    {
        _isDirty = true;
        FooterStatusText.Text = status;
        UpdateHeader();
    }

    private void SaveUndoPoint()
    {
        _undoHistory.Add(new UndoSnapshot(
            JsonSerializer.Serialize(_project, ProjectJsonOptions),
            _selectedRung?.Id,
            _selectedElement?.Id,
            _isDirty));
        if (_undoHistory.Count > 100)
        {
            _undoHistory.RemoveAt(0);
        }
        UndoButton.IsEnabled = true;
    }

    private void ClearUndoHistory()
    {
        _undoHistory.Clear();
        UndoButton.IsEnabled = false;
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => UndoLastChange();

    private void UndoLastChange()
    {
        if (_undoHistory.Count == 0)
        {
            return;
        }

        var snapshot = _undoHistory[^1];
        _undoHistory.RemoveAt(_undoHistory.Count - 1);
        var restored = JsonSerializer.Deserialize<LadderProject>(snapshot.ProjectJson, ProjectJsonOptions);
        if (restored is null)
        {
            return;
        }

        restored.Rungs ??= [];
        foreach (var rung in restored.Rungs)
        {
            rung.Elements ??= [];
            NormalizeElementCollections(rung.Elements);
        }

        _project = restored;
        _selectedRung = snapshot.SelectedRungId is Guid rungId
            ? _project.Rungs.FirstOrDefault(rung => rung.Id == rungId)
            : _project.Rungs.FirstOrDefault();
        _selectedElement = snapshot.SelectedElementId is Guid elementId
            ? EnumerateProjectElements().FirstOrDefault(element => element.Id == elementId)
            : null;
        _isDirty = snapshot.IsDirty;
        _outputStates.Clear();
        _sensorStates.Clear();
        _timerDoneStates.Clear();
        _timerRuntimeStates.Clear();
        _lastTimerUpdateUtc = DateTime.UtcNow;
        RefreshAll();
        FooterStatusText.Text = T("UndoApplied");
        UndoButton.IsEnabled = _undoHistory.Count > 0;
    }

    private void RebuildRungs()
    {
        RungsPanel.Children.Clear();

        if (_project.Rungs.Count == 0)
        {
            var empty = new Border
            {
                Background = WhiteBrush,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(30),
                Margin = new Thickness(0, 20, 0, 0),
            };
            empty.Child = new TextBlock
            {
                Text = T("NoRungs"),
                Foreground = MutedBrush,
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            RungsPanel.Children.Add(empty);
            return;
        }

        for (var index = 0; index < _project.Rungs.Count; index++)
        {
            RungsPanel.Children.Add(CreateRungCard(_project.Rungs[index], index));
        }
    }

    private Border CreateRungCard(LadderRung rung, int rungIndex)
    {
        var isSelected = ReferenceEquals(rung, _selectedRung);
        var powered = EvaluateRung(rung);
        var powerBrush = powered ? GreenBrush : InkBrush;

        var outer = new Border
        {
            Background = WhiteBrush,
            BorderBrush = isSelected ? OrangeBrush : LineBrush,
            BorderThickness = new Thickness(isSelected ? 2 : 1),
            CornerRadius = new CornerRadius(0),
            Margin = new Thickness(0, 0, 0, 13),
            Padding = new Thickness(0),
            Tag = rung,
        };
        outer.MouseLeftButtonDown += (_, eventArgs) =>
        {
            if (FindVisualAncestor<ButtonBase>(eventArgs.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            _selectedRung = rung;
            _selectedElement = null;
            RefreshAll();
            eventArgs.Handled = true;
        };

        var maxParallelRows = rung.Elements.Count == 0
            ? 0
            : rung.Elements.Max(element => element.ParallelBranches.Count);
        var rungVisualHeight = 132 + maxParallelRows * 116;
        var grid = new Grid { MinHeight = rungVisualHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });

        var labelPanel = new StackPanel
        {
            Margin = new Thickness(13, 18, 8, 12),
        };
        labelPanel.Children.Add(new TextBlock
        {
            Text = $"{rungIndex + 1:000}",
            Foreground = OrangeBrush,
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Bold,
            FontSize = 13,
        });
        labelPanel.Children.Add(new TextBlock
        {
            Text = powered ? T("Powered") : T("Waiting"),
            Foreground = powered ? GreenBrush : MutedBrush,
            FontSize = 8,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 5, 0, 0),
        });
        labelPanel.Children.Add(new TextBlock
        {
            Text = TF("ElementCount", EnumerateElements(rung).Count()),
            Foreground = MutedBrush,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 9,
            Margin = new Thickness(0, 10, 0, 0),
        });
        grid.Children.Add(labelPanel);

        var leftRail = new Border
        {
            Width = 4,
            Height = rungVisualHeight - 34,
            Background = InkBrush,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        Grid.SetColumn(leftRail, 1);
        grid.Children.Add(leftRail);

        var rightRail = new Border
        {
            Width = 4,
            Height = rungVisualHeight - 34,
            Background = InkBrush,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        Grid.SetColumn(rightRail, 3);
        grid.Children.Add(rightRail);

        var scroller = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 9, 0, 5),
        };
        Grid.SetColumn(scroller, 2);

        var line = new DockPanel
        {
            LastChildFill = true,
            VerticalAlignment = VerticalAlignment.Top,
            MinWidth = 540,
        };
        var entryWire = CreateWire(powerBrush, 30);
        DockPanel.SetDock(entryWire, Dock.Left);
        line.Children.Add(entryWire);

        if (rung.Elements.Count == 0)
        {
            var emptyRung = new Border
            {
                Width = 300,
                Height = 52,
                BorderBrush = LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                Background = CardBrush,
                Child = new TextBlock
                {
                    Text = T("EmptyRung"),
                    Foreground = MutedBrush,
                    FontSize = 10,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                },
            };
            DockPanel.SetDock(emptyRung, Dock.Left);
            line.Children.Add(emptyRung);
        }
        else
        {
            for (var elementIndex = 0; elementIndex < rung.Elements.Count; elementIndex++)
            {
                var stage = CreateElementStage(rung, rung.Elements[elementIndex], powered);
                DockPanel.SetDock(stage, Dock.Left);
                line.Children.Add(stage);
                if (elementIndex < rung.Elements.Count - 1)
                {
                    var interconnect = CreateWire(powerBrush, 34);
                    DockPanel.SetDock(interconnect, Dock.Left);
                    line.Children.Add(interconnect);
                }
            }
        }

        line.Children.Add(new Border
        {
            MinWidth = 34,
            Height = 3,
            Background = powerBrush,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 49, 0, 0),
        });

        scroller.Content = line;
        grid.Children.Add(scroller);
        outer.Child = grid;
        return outer;
    }

    private static Border CreateWire(Brush brush, double width)
    {
        return new Border
        {
            Width = width,
            Height = 3,
            Background = brush,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 49, 0, 0),
        };
    }

    private FrameworkElement CreateElementStage(LadderRung rung, LadderElement element, bool rungPowered)
    {
        if (element.ParallelBranches.Count == 0)
        {
            return CreateElementCard(rung, element, rungPowered);
        }

        const double cardWidth = 112;
        const double cardHeight = 101;
        const double branchGap = 24;
        const double branchRowHeight = 116;
        var maxBranchElements = Math.Max(1, element.ParallelBranches.Max(branch => branch.Elements.Count));
        var stageWidth = Math.Max(cardWidth, maxBranchElements * cardWidth + (maxBranchElements + 1) * branchGap);
        var stageHeight = cardHeight + element.ParallelBranches.Count * branchRowHeight;
        var canvas = new Canvas
        {
            Width = stageWidth,
            Height = stageHeight,
            Background = Brushes.Transparent,
        };

        AddCanvasLine(canvas, 0, cardHeight / 2, stageWidth, 3, rungPowered ? GreenBrush : InkBrush);
        var lastBranchCenter = cardHeight +
                               (element.ParallelBranches.Count - 1) * branchRowHeight +
                               (branchRowHeight / 2);
        AddCanvasLine(canvas, 0, cardHeight / 2, 3, lastBranchCenter - cardHeight / 2, InkBrush);
        AddCanvasLine(canvas, stageWidth - 3, cardHeight / 2, 3, lastBranchCenter - cardHeight / 2, InkBrush);

        var primaryCard = CreateElementCard(rung, element, rungPowered);
        Canvas.SetLeft(primaryCard, (stageWidth - cardWidth) / 2);
        Canvas.SetTop(primaryCard, 0);
        canvas.Children.Add(primaryCard);

        for (var branchIndex = 0; branchIndex < element.ParallelBranches.Count; branchIndex++)
        {
            var branch = element.ParallelBranches[branchIndex];
            var branchTop = cardHeight + branchIndex * branchRowHeight + 8;
            var branchCenter = branchTop + cardHeight / 2;
            AddCanvasLine(canvas, 0, branchCenter, stageWidth, 3, rungPowered ? GreenBrush : InkBrush);

            if (branch.Elements.Count == 0)
            {
                continue;
            }

            var cardsWidth = branch.Elements.Count * cardWidth + (branch.Elements.Count - 1) * branchGap;
            var startLeft = (stageWidth - cardsWidth) / 2;
            for (var elementIndex = 0; elementIndex < branch.Elements.Count; elementIndex++)
            {
                var branchCard = CreateElementCard(rung, branch.Elements[elementIndex], rungPowered);
                Canvas.SetLeft(branchCard, startLeft + elementIndex * (cardWidth + branchGap));
                Canvas.SetTop(branchCard, branchTop);
                canvas.Children.Add(branchCard);
            }
        }

        return canvas;
    }

    private static void AddCanvasLine(Canvas canvas, double left, double top, double width, double height, Brush brush)
    {
        var line = new Border
        {
            Width = width,
            Height = height,
            Background = brush,
        };
        Canvas.SetLeft(line, left);
        Canvas.SetTop(line, top);
        canvas.Children.Add(line);
    }

    private Border CreateElementCard(LadderRung rung, LadderElement element, bool rungPowered)
    {
        var isContact = IsContactKind(element.Kind);
        var contactState = isContact && GetContactSignalState(element);
        var followsOutput = isContact && IsOutputLinkedContact(element);
        var linkedSensor = isContact ? FindLinkedSensor(element) : null;
        var followsSensor = linkedSensor is not null;
        var linkedTimer = isContact ? FindLinkedTimer(element) : null;
        var followsTimer = linkedTimer is not null;
        var outputState = IsOutputKind(element.Kind) && GetOutputState(element);
        var timerRuntime = IsTimerKind(element.Kind) ? GetTimerRuntime(element) : null;
        var logicalState = _simulationRunning && (isContact
            ? EvaluateContact(element)
            : IsTimerKind(element.Kind) ? timerRuntime!.Input : outputState);
        var isSelected = ReferenceEquals(element, _selectedElement);
        var border = new Border
        {
            Width = 112,
            Height = 101,
            Background = isSelected ? SelectedCardBrush : logicalState ? ActiveCardBrush : CardBrush,
            BorderBrush = isSelected ? OrangeBrush : logicalState ? GreenBrush : LineBrush,
            BorderThickness = new Thickness(isSelected ? 2 : 1),
            CornerRadius = new CornerRadius(0),
            Padding = new Thickness(7, 5, 7, 5),
            ToolTip = T("SelectTooltip"),
            Tag = element,
        };
        border.MouseLeftButtonDown += (_, eventArgs) =>
        {
            if (FindVisualAncestor<ButtonBase>(eventArgs.OriginalSource as DependencyObject) is not null)
            {
                return;
            }

            _selectedRung = rung;
            _selectedElement = element;
            RefreshAll();
            eventArgs.Handled = true;
        };

        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var labels = new StackPanel();
        labels.Children.Add(new TextBlock
        {
            Text = element.Address,
            Foreground = OrangeBrush,
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Bold,
            FontSize = 9,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var nameText = new TextBlock
        {
            Text = element.Name,
            Foreground = MutedBrush,
            FontWeight = FontWeights.SemiBold,
            FontSize = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Cursor = Cursors.IBeam,
            ToolTip = T("InlineRenameTooltip"),
        };
        nameText.MouseLeftButtonDown += (_, eventArgs) =>
        {
            if (eventArgs.ClickCount < 2)
            {
                return;
            }

            _selectedRung = rung;
            _selectedElement = element;
            BeginInlineRename(rung, element, labels, nameText);
            eventArgs.Handled = true;
        };
        labels.Children.Add(nameText);
        panel.Children.Add(labels);

        var symbol = new TextBlock
        {
            Text = element.Kind switch
            {
                LadderElementKind.NormallyOpenContact => "| |",
                LadderElementKind.NormallyClosedContact => "|/|",
                LadderElementKind.TimerDoneNormallyOpenContact => "|DN|",
                LadderElementKind.TimerDoneNormallyClosedContact => "|/DN|",
                LadderElementKind.LowLevelSensor => "[L↓]",
                LadderElementKind.HighLevelSensor => "[H↑]",
                LadderElementKind.TimerOnDelay => "[TON]",
                LadderElementKind.Coil => "( )",
                LadderElementKind.Led => "(●)",
                _ => "(M)",
            },
            Foreground = IsTimerKind(element.Kind) && timerRuntime!.Done
                ? GreenBrush
                : element.Kind == LadderElementKind.Led && outputState
                ? (_animationPhase ? BrightGreenBrush : GreenBrush)
                : logicalState || (IsOutputKind(element.Kind) && rungPowered) ? GreenBrush : InkBrush,
            FontFamily = new FontFamily("Consolas"),
            FontSize = IsOutputKind(element.Kind) ? 24 : 23,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        if (element.Kind == LadderElementKind.Motor && outputState)
        {
            symbol.RenderTransform = new RotateTransform(_animationPhase ? 25 : -25);
        }
        Grid.SetRow(symbol, 1);
        panel.Children.Add(symbol);

        if (isContact)
        {
            var stateButton = new Button
            {
                Content = contactState ? T("InputStateHigh").Replace("INPUT: ", string.Empty).Replace("GİRİŞ: ", string.Empty) : T("InputStateLow").Replace("INPUT: ", string.Empty).Replace("GİRİŞ: ", string.Empty),
                Height = 25,
                Background = contactState ? ActiveCardBrush : CardBrush,
                Foreground = contactState ? GreenBrush : MutedBrush,
                BorderBrush = contactState ? GreenBrush : LineBrush,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 8,
                Cursor = _simulationRunning && !followsOutput && !followsSensor && !followsTimer ? Cursors.Hand : Cursors.Arrow,
                IsEnabled = true,
                IsHitTestVisible = _simulationRunning && !followsOutput && !followsSensor && !followsTimer,
                Focusable = _simulationRunning && !followsOutput && !followsSensor && !followsTimer,
                ToolTip = followsOutput
                    ? TF("OutputLinkedTooltip", element.Address)
                    : followsTimer
                        ? TF("TimerLinkedTooltip", element.Address)
                    : followsSensor
                        ? linkedSensor!.Kind == LadderElementKind.LowLevelSensor
                            ? TF("LowSensorTooltip", _project.LowLevelThreshold)
                            : TF("HighSensorTooltip", _project.HighLevelThreshold)
                    : _simulationRunning ? T("ToggleInputTooltip") : T("StartSimulationTooltip"),
                Tag = element,
            };
            stateButton.Click += (_, eventArgs) =>
            {
                SetInputState(element.Address, !contactState);
                FooterStatusText.Text = TF("InputChangedStatus", element.Address, !contactState ? "1 / HIGH" : "0 / LOW");
                RefreshAll();
                eventArgs.Handled = true;
            };
            Grid.SetRow(stateButton, 2);
            panel.Children.Add(stateButton);
        }
        else if (IsTimerKind(element.Kind))
        {
            var state = new TextBlock
            {
                Text = $"DN:{(timerRuntime!.Done ? 1 : 0)} · ET:{timerRuntime.ElapsedMilliseconds / 1000:0.0}s / PT:{element.PresetMilliseconds / 1000:0.0}s",
                Foreground = timerRuntime.Done ? GreenBrush : MutedBrush,
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 7.5,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetRow(state, 2);
            panel.Children.Add(state);
        }
        else
        {
            var state = new TextBlock
            {
                Text = GetOutputStateText(element, outputState),
                Foreground = outputState ? GreenBrush : MutedBrush,
                FontFamily = new FontFamily("Consolas"),
                FontWeight = FontWeights.Bold,
                FontSize = 9,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            Grid.SetRow(state, 2);
            panel.Children.Add(state);
        }

        border.Child = panel;
        return border;
    }

    private void BeginInlineRename(
        LadderRung rung,
        LadderElement element,
        StackPanel labels,
        TextBlock nameText)
    {
        var index = labels.Children.IndexOf(nameText);
        if (index < 0)
        {
            return;
        }

        var editor = new TextBox
        {
            Text = element.Name,
            MinWidth = 94,
            Height = 23,
            Padding = new Thickness(3, 2, 3, 2),
            BorderBrush = OrangeBrush,
            BorderThickness = new Thickness(1),
            Background = WhiteBrush,
            Foreground = InkBrush,
            FontSize = 9,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        var completed = false;

        void FinishRename(bool save)
        {
            if (completed)
            {
                return;
            }

            var newName = editor.Text.Trim();
            if (save && string.IsNullOrWhiteSpace(newName))
            {
                editor.BorderBrush = RedBrush;
                editor.SelectAll();
                return;
            }

            completed = true;
            if (save && !string.Equals(element.Name, newName, StringComparison.Ordinal))
            {
                SaveUndoPoint();
                element.Name = newName;
                _selectedRung = rung;
                _selectedElement = element;
                MarkDirty(T("ElementNameUpdated"));
            }

            RefreshAll();
        }

        editor.KeyDown += (_, eventArgs) =>
        {
            if (eventArgs.Key == Key.Enter)
            {
                FinishRename(save: true);
                eventArgs.Handled = true;
            }
            else if (eventArgs.Key == Key.Escape)
            {
                FinishRename(save: false);
                eventArgs.Handled = true;
            }
        };
        editor.LostKeyboardFocus += (_, _) => FinishRename(save: false);

        labels.Children.RemoveAt(index);
        labels.Children.Insert(index, editor);
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            editor.Focus();
            editor.SelectAll();
        }));
    }

    private bool EvaluateContact(LadderElement element)
    {
        var signalState = GetContactSignalState(element);
        return element.Kind switch
        {
            LadderElementKind.NormallyOpenContact or
                LadderElementKind.TimerDoneNormallyOpenContact or
                LadderElementKind.LowLevelSensor or
                LadderElementKind.HighLevelSensor => signalState,
            LadderElementKind.NormallyClosedContact or
                LadderElementKind.TimerDoneNormallyClosedContact => !signalState,
            _ => true,
        };
    }

    private static bool EvaluateContactWithState(
        LadderElement element,
        IReadOnlyDictionary<string, bool> outputState,
        IReadOnlyDictionary<string, bool> sensorState,
        IReadOnlyDictionary<string, bool> timerState)
    {
        var signalState = timerState.TryGetValue(SignalKey(element), out var linkedTimerState)
            ? linkedTimerState
            : outputState.TryGetValue(SignalKey(element), out var linkedState)
            ? linkedState
            : sensorState.TryGetValue(SignalKey(element), out var linkedSensorState)
                ? linkedSensorState
                : element.InputState;
        return element.Kind switch
        {
            LadderElementKind.NormallyOpenContact or
                LadderElementKind.TimerDoneNormallyOpenContact or
                LadderElementKind.LowLevelSensor or
                LadderElementKind.HighLevelSensor => signalState,
            LadderElementKind.NormallyClosedContact or
                LadderElementKind.TimerDoneNormallyClosedContact => !signalState,
            _ => true,
        };
    }

    private static bool EvaluateRungWithState(
        LadderRung rung,
        IReadOnlyDictionary<string, bool> outputState,
        IReadOnlyDictionary<string, bool> sensorState,
        IReadOnlyDictionary<string, bool> timerState)
    {
        var contacts = rung.Elements.Where(item => IsContactKind(item.Kind)).ToList();
        return contacts.Count == 0 ||
               contacts.All(contact => EvaluateContactStageWithState(contact, outputState, sensorState, timerState));
    }

    private static bool EvaluateContactStageWithState(
        LadderElement contact,
        IReadOnlyDictionary<string, bool> outputState,
        IReadOnlyDictionary<string, bool> sensorState,
        IReadOnlyDictionary<string, bool> timerState)
    {
        if (EvaluateContactWithState(contact, outputState, sensorState, timerState))
        {
            return true;
        }

        return contact.ParallelBranches.Any(branch =>
        {
            var branchContacts = branch.Elements.Where(element => IsContactKind(element.Kind)).ToList();
            return branchContacts.Count > 0 &&
                   branchContacts.All(element => EvaluateContactStageWithState(element, outputState, sensorState, timerState));
        });
    }

    private bool EvaluateRung(LadderRung rung)
    {
        if (!_simulationRunning)
        {
            return false;
        }

        return EvaluateRungWithState(rung, _outputStates, _sensorStates, _timerDoneStates);
    }

    private bool GetOutputState(LadderElement output)
    {
        return _simulationRunning &&
               _outputStates.TryGetValue(SignalKey(output), out var state) &&
               state;
    }

    private bool GetContactSignalState(LadderElement contact)
    {
        if (IsSensorKind(contact.Kind))
        {
            return contact.InputState;
        }

        if (IsTimerContactKind(contact.Kind))
        {
            return _timerDoneStates.TryGetValue(SignalKey(contact), out var timerDone) && timerDone;
        }

        return _timerDoneStates.TryGetValue(SignalKey(contact), out var linkedTimerState)
            ? linkedTimerState
            : _outputStates.TryGetValue(SignalKey(contact), out var linkedState)
            ? linkedState
            : _sensorStates.TryGetValue(SignalKey(contact), out var linkedSensorState)
                ? linkedSensorState
                : contact.InputState;
    }

    private bool IsOutputLinkedContact(LadderElement contact) =>
        IsManualContactKind(contact.Kind) && EnumerateProjectElements()
            .Any(element => IsOutputKind(element.Kind) && SameSignal(element, contact));

    private bool IsSensorLinkedContact(LadderElement contact) =>
        IsManualContactKind(contact.Kind) && FindLinkedSensor(contact) is not null;

    private bool IsTimerLinkedContact(LadderElement contact) =>
        IsContactKind(contact.Kind) && FindLinkedTimer(contact) is not null;

    private LadderElement? FindLinkedSensor(LadderElement contact) =>
        EnumerateProjectElements()
            .FirstOrDefault(element => IsSensorKind(element.Kind) && SameSignal(element, contact));

    private LadderElement? FindLinkedTimer(LadderElement contact) =>
        EnumerateProjectElements()
            .FirstOrDefault(element => IsTimerKind(element.Kind) && SameSignal(element, contact));

    private TimerRuntimeState GetTimerRuntime(LadderElement timer)
    {
        return _timerRuntimeStates.TryGetValue(SignalKey(timer), out var runtime)
            ? runtime
            : new TimerRuntimeState();
    }

    private string GetOutputStateText(LadderElement element, bool state)
    {
        if (!state)
        {
            return "0 · OFF";
        }

        return element.Kind switch
        {
            LadderElementKind.Led => _animationPhase ? "1 · LED ●" : "1 · LED ○",
            LadderElementKind.Motor => T("MotorRunning"),
            _ => "1 · ON",
        };
    }

    private static bool IsManualContactKind(LadderElementKind kind) =>
        kind is LadderElementKind.NormallyOpenContact or LadderElementKind.NormallyClosedContact;

    private static bool IsTimerContactKind(LadderElementKind kind) =>
        kind is LadderElementKind.TimerDoneNormallyOpenContact or LadderElementKind.TimerDoneNormallyClosedContact;

    private static bool IsSensorKind(LadderElementKind kind) =>
        kind is LadderElementKind.LowLevelSensor or LadderElementKind.HighLevelSensor;

    private static bool IsContactKind(LadderElementKind kind) =>
        IsManualContactKind(kind) || IsTimerContactKind(kind) || IsSensorKind(kind);

    private static bool IsTimerKind(LadderElementKind kind) => kind == LadderElementKind.TimerOnDelay;

    private static bool IsOutputKind(LadderElementKind kind) =>
        kind is LadderElementKind.Coil or LadderElementKind.Led or LadderElementKind.Motor;

    private static bool IsTerminalKind(LadderElementKind kind) => IsOutputKind(kind) || IsTimerKind(kind);

    private static bool IsNormallyClosedContact(LadderElementKind kind) =>
        kind is LadderElementKind.NormallyClosedContact or LadderElementKind.TimerDoneNormallyClosedContact;

    private static IEnumerable<LadderElement> EnumerateElements(LadderRung rung)
    {
        foreach (var element in rung.Elements)
        {
            foreach (var nested in EnumerateElementTree(element))
            {
                yield return nested;
            }
        }
    }

    private static IEnumerable<LadderElement> EnumerateElementTree(LadderElement element)
    {
        yield return element;
        foreach (var branch in element.ParallelBranches)
        {
            foreach (var branchElement in branch.Elements)
            {
                foreach (var nested in EnumerateElementTree(branchElement))
                {
                    yield return nested;
                }
            }
        }
    }

    private IEnumerable<LadderElement> EnumerateProjectElements() =>
        _project.Rungs.SelectMany(EnumerateElements);

    private static bool SameSignal(LadderElement left, LadderElement right)
    {
        return string.Equals(left.Address.Trim(), right.Address.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private void SetInputState(string address, bool state)
    {
        foreach (var contact in EnumerateProjectElements()
                     .Where(item => IsManualContactKind(item.Kind) &&
                                    string.Equals(item.Address.Trim(), address.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            contact.InputState = state;
        }
    }

    private void RebuildOutputMonitor()
    {
        OutputMonitorPanel.Children.Clear();
        var outputs = EnumerateProjectElements()
            .Where(element => IsOutputKind(element.Kind))
            .GroupBy(element => element.Address.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        OutputCountText.Text = TF("OutputCount", outputs.Count);
        if (outputs.Count == 0)
        {
            OutputMonitorPanel.Children.Add(new TextBlock
            {
                Text = T("NoOutputs"),
                Foreground = MutedBrush,
                FontSize = 10,
                Margin = new Thickness(0, 8, 0, 0),
            });
            return;
        }

        foreach (var output in outputs)
        {
            var state = GetOutputState(output);
            var row = new Border
            {
                Background = state ? ActiveCardBrush : CardBrush,
                BorderBrush = state ? GreenBrush : LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 0, 0, 6),
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = new TextBlock
            {
                Text = $"{output.Address}  ·  {output.Name}",
                Foreground = InkBrush,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var status = new Border
            {
                Background = state ? BrightGreenBrush : WhiteBrush,
                BorderBrush = state ? GreenBrush : LineBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(7, 3, 7, 3),
                Child = new TextBlock
                {
                    Text = state ? "1 · ON" : "0 · OFF",
                    Foreground = state ? InkBrush : MutedBrush,
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = FontWeights.Bold,
                    FontSize = 8,
                },
            };
            Grid.SetColumn(status, 1);
            grid.Children.Add(label);
            grid.Children.Add(status);
            row.Child = grid;
            OutputMonitorPanel.Children.Add(row);
        }
    }

    private void RefreshPropertiesPanel()
    {
        var enabled = _selectedElement is not null;
        ElementNameBox.IsEnabled = enabled;
        ElementAddressBox.IsEnabled = enabled;
        ApplyPropertiesButton.IsEnabled = enabled;

        if (_selectedElement is null)
        {
            SelectedElementTypeText.Text = T("NoElementSelected");
            ElementNameBox.Text = string.Empty;
            ElementAddressBox.Text = string.Empty;
            TimerPresetBox.Text = string.Empty;
            TimerPropertiesPanel.Visibility = Visibility.Collapsed;
            TimerBitPropertiesPanel.Visibility = Visibility.Collapsed;
            ContactStateButton.IsEnabled = false;
            ContactStateButton.Visibility = Visibility.Collapsed;
            return;
        }

        SelectedElementTypeText.Text = _selectedElement.Kind switch
        {
            LadderElementKind.NormallyOpenContact => T("NoContact"),
            LadderElementKind.NormallyClosedContact => T("NcContact"),
            LadderElementKind.TimerDoneNormallyOpenContact => T("TimerDoneNoContact"),
            LadderElementKind.TimerDoneNormallyClosedContact => T("TimerDoneNcContact"),
            LadderElementKind.LowLevelSensor => T("LowLevelSensor"),
            LadderElementKind.HighLevelSensor => T("HighLevelSensor"),
            LadderElementKind.TimerOnDelay => T("TimerOnDelay"),
            LadderElementKind.Coil => T("Coil"),
            LadderElementKind.Led => T("LedOutput"),
            _ => T("MotorOutput"),
        };
        ElementNameBox.Text = _selectedElement.Name;
        ElementAddressBox.Text = _selectedElement.Address;
        var isTimer = IsTimerKind(_selectedElement.Kind);
        var isTimerContact = IsTimerContactKind(_selectedElement.Kind);
        TimerPropertiesPanel.Visibility = isTimer ? Visibility.Visible : Visibility.Collapsed;
        TimerBitPropertiesPanel.Visibility = isTimerContact ? Visibility.Visible : Visibility.Collapsed;
        TimerPresetBox.Text = isTimer
            ? (_selectedElement.PresetMilliseconds / 1000).ToString("0.###", CultureInfo.CurrentCulture)
            : string.Empty;

        var isContact = IsContactKind(_selectedElement.Kind);
        var followsOutput = isContact && IsOutputLinkedContact(_selectedElement);
        var linkedSensor = isContact ? FindLinkedSensor(_selectedElement) : null;
        var followsSensor = linkedSensor is not null;
        var linkedTimer = isContact ? FindLinkedTimer(_selectedElement) : null;
        var followsTimer = linkedTimer is not null;
        var sensorLinkedContact = IsSensorLinkedContact(_selectedElement);
        var timerLinkedContact = IsTimerLinkedContact(_selectedElement);
        ElementAddressBox.IsEnabled = enabled && !followsOutput && !sensorLinkedContact && !timerLinkedContact;
        ElementAddressBox.ToolTip = followsOutput
            ? TF("OutputLinkedTooltip", _selectedElement.Address)
            : timerLinkedContact
                ? TF("TimerLinkedTooltip", _selectedElement.Address)
            : sensorLinkedContact
                ? TF("SensorLinkedTooltip", _selectedElement.Address)
                : null;
        ContactStateButton.Visibility = isContact ? Visibility.Visible : Visibility.Collapsed;
        ContactStateButton.IsEnabled = isContact;
        ContactStateButton.IsHitTestVisible = isContact && _simulationRunning && !followsOutput && !followsSensor && !followsTimer;
        ContactStateButton.Focusable = isContact && _simulationRunning && !followsOutput && !followsSensor && !followsTimer;
        RefreshSelectedLiveState();
    }

    private void RefreshSelectedLiveState()
    {
        if (_selectedElement is null || !IsContactKind(_selectedElement.Kind))
        {
            return;
        }

        var followsTimer = FindLinkedTimer(_selectedElement) is not null;
        var followsSensor = FindLinkedSensor(_selectedElement) is not null;
        var followsOutput = IsOutputLinkedContact(_selectedElement);
        ContactStateButton.Content = followsTimer
            ? (GetContactSignalState(_selectedElement) ? T("TimerStateHigh") : T("TimerStateLow"))
            : followsSensor
                ? (GetContactSignalState(_selectedElement) ? T("SensorStateHigh") : T("SensorStateLow"))
                : followsOutput
                    ? (GetContactSignalState(_selectedElement) ? T("LinkedInputStateHigh") : T("LinkedInputStateLow"))
                    : (_selectedElement.InputState ? T("InputStateHigh") : T("InputStateLow"));
    }

    private void SimulationToggle_Click(object sender, RoutedEventArgs e)
    {
        _simulationRunning = !_simulationRunning;
        if (_simulationRunning)
        {
            _animationPhase = true;
            _animationTick = 0;
            _lastTimerUpdateUtc = DateTime.UtcNow;
            foreach (var runtime in _timerRuntimeStates.Values)
            {
                runtime.Input = false;
                runtime.Done = false;
                runtime.ElapsedMilliseconds = 0;
            }
            _timerDoneStates.Clear();
            _simulationTimer.Start();
            FooterStatusText.Text = T("SimulationStartedStatus");
        }
        else
        {
            _simulationTimer.Stop();
            _animationPhase = false;
            _lastTimerUpdateUtc = DateTime.UtcNow;
            FooterStatusText.Text = T("SimulationStoppedStatus");
        }

        RefreshAll();
    }

    private void TankLevelSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded || _updatingTankLevelUi)
        {
            return;
        }

        _project.TankLevel = Math.Clamp(e.NewValue, 0, 100);
        FooterStatusText.Text = TF("TankLevelChanged", _project.TankLevel);
        RefreshAll();
    }

    private void AddRung_Click(object sender, RoutedEventArgs e)
    {
        SaveUndoPoint();
        var rung = new LadderRung();
        _project.Rungs.Add(rung);
        _selectedRung = rung;
        _selectedElement = null;
        MarkDirty(T("NewRungAdded"));
        RefreshAll();
    }

    private void AddNoContact_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.NormallyOpenContact);
    private void AddNcContact_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.NormallyClosedContact);
    private void AddTimerDoneNoContact_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.TimerDoneNormallyOpenContact);
    private void AddTimerDoneNcContact_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.TimerDoneNormallyClosedContact);
    private void AddLowLevelSensor_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.LowLevelSensor);
    private void AddHighLevelSensor_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.HighLevelSensor);
    private void AddTonTimer_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.TimerOnDelay);
    private void AddCoil_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.Coil);
    private void AddLed_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.Led);
    private void AddMotor_Click(object sender, RoutedEventArgs e) => AddElement(LadderElementKind.Motor);

    private void AddParallelBranch_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedRung is null ||
            _selectedElement is null ||
            !IsContactKind(_selectedElement.Kind) ||
            !_selectedRung.Elements.Contains(_selectedElement))
        {
            MessageBox.Show(T("SelectContactForBranch"), "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var contactCount = EnumerateProjectElements().Count(element => IsContactKind(element.Kind));
        var rungOutput = _selectedRung.Elements.FirstOrDefault(element => IsOutputKind(element.Kind));
        var branchContact = new LadderElement
        {
            Kind = LadderElementKind.NormallyOpenContact,
            Name = rungOutput?.Name ?? $"BRANCH_{contactCount + 1}",
            Address = rungOutput?.Address ?? $"I0.{contactCount}",
        };
        SaveUndoPoint();
        _selectedElement.ParallelBranches.Add(new LadderBranch
        {
            Elements = [branchContact],
        });
        _selectedElement = branchContact;
        MarkDirty(T("ParallelBranchAdded"));
        RefreshAll();
    }

    private void AddElement(LadderElementKind kind)
    {
        if (_selectedRung is null)
        {
            MessageBox.Show(T("SelectRungFirst"), "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var allElements = EnumerateProjectElements().ToList();
        var inputCount = allElements.Count(item => IsManualContactKind(item.Kind) || IsSensorKind(item.Kind));
        var outputCount = allElements.Count(item => IsOutputKind(item.Kind));
        var timerCount = allElements.Count(item => IsTimerKind(item.Kind));
        var selectedTimer = IsTimerKind(_selectedElement?.Kind ?? LadderElementKind.Coil)
            ? _selectedElement
            : allElements.FirstOrDefault(item => IsTimerKind(item.Kind));
        var element = IsTimerKind(kind)
            ? new LadderElement
            {
                Kind = kind,
                Name = $"TIMER_{timerCount + 1}",
                Address = $"T{timerCount + 1}",
                PresetMilliseconds = 3000,
            }
            : IsOutputKind(kind)
            ? new LadderElement
            {
                Kind = kind,
                Name = kind switch
                {
                    LadderElementKind.Led => $"LED_{outputCount + 1}",
                    LadderElementKind.Motor => $"MOTOR_{outputCount + 1}",
                    _ => $"OUTPUT_{outputCount + 1}",
                },
                Address = $"Q0.{outputCount}",
            }
            : IsTimerContactKind(kind)
            ? new LadderElement
            {
                Kind = kind,
                Name = selectedTimer?.Name ?? $"TIMER_{timerCount + 1}",
                Address = selectedTimer?.Address ?? $"T{timerCount + 1}",
            }
            : new LadderElement
            {
                Kind = kind,
                Name = kind switch
                {
                    LadderElementKind.LowLevelSensor => $"LOW_LEVEL_{inputCount + 1}",
                    LadderElementKind.HighLevelSensor => $"HIGH_LEVEL_{inputCount + 1}",
                    _ => $"INPUT_{inputCount + 1}",
                },
                Address = $"I0.{inputCount}",
            };

        SaveUndoPoint();
        if (IsContactKind(kind) &&
            _selectedElement is not null &&
            TryFindContainingElementList(_selectedRung, _selectedElement, out var selectedList) &&
            !ReferenceEquals(selectedList, _selectedRung.Elements))
        {
            var selectedIndex = selectedList.IndexOf(_selectedElement);
            selectedList.Insert(selectedIndex + 1, element);
        }
        else if (IsTerminalKind(kind))
        {
            _selectedRung.Elements.Add(element);
        }
        else
        {
            var firstTerminal = _selectedRung.Elements.FindIndex(item => IsTerminalKind(item.Kind));
            if (firstTerminal < 0)
            {
                _selectedRung.Elements.Add(element);
            }
            else
            {
                _selectedRung.Elements.Insert(firstTerminal, element);
            }
        }

        _selectedElement = element;
        MarkDirty(TF("ElementAdded", SelectedTypeLabel(element.Kind)));
        RefreshAll();
    }

    private static string SelectedTypeLabel(LadderElementKind kind) => kind switch
    {
        LadderElementKind.NormallyOpenContact => T("NoContact"),
        LadderElementKind.NormallyClosedContact => T("NcContact"),
        LadderElementKind.TimerDoneNormallyOpenContact => T("TimerDoneNoContact"),
        LadderElementKind.TimerDoneNormallyClosedContact => T("TimerDoneNcContact"),
        LadderElementKind.LowLevelSensor => T("LowLevelSensor"),
        LadderElementKind.HighLevelSensor => T("HighLevelSensor"),
        LadderElementKind.TimerOnDelay => T("TimerOnDelay"),
        LadderElementKind.Coil => T("Coil"),
        LadderElementKind.Led => T("Led"),
        _ => T("Motor"),
    };

    private void MoveElementLeft_Click(object sender, RoutedEventArgs e) => MoveSelectedElement(-1);
    private void MoveElementRight_Click(object sender, RoutedEventArgs e) => MoveSelectedElement(1);

    private void MoveSelectedElement(int offset)
    {
        if (_selectedRung is null || _selectedElement is null)
        {
            return;
        }

        if (!TryFindContainingElementList(_selectedRung, _selectedElement, out var elementList))
        {
            return;
        }

        var oldIndex = elementList.IndexOf(_selectedElement);
        var newIndex = oldIndex + offset;
        if (oldIndex < 0 || newIndex < 0 || newIndex >= elementList.Count)
        {
            return;
        }

        SaveUndoPoint();
        elementList.RemoveAt(oldIndex);
        elementList.Insert(newIndex, _selectedElement);
        MarkDirty(T("ElementMoved"));
        RefreshAll();
    }

    private void DeleteSelectedElement_Click(object sender, RoutedEventArgs e) => DeleteSelectedElement();

    private void DeleteSelectedElement()
    {
        if (_selectedRung is null || _selectedElement is null)
        {
            return;
        }

        if (!TryFindContainingElementList(_selectedRung, _selectedElement, out var elementList))
        {
            return;
        }

        SaveUndoPoint();
        elementList.Remove(_selectedElement);
        RemoveEmptyBranches(_selectedRung.Elements);
        _selectedElement = null;
        MarkDirty(T("ElementDeleted"));
        RefreshAll();
    }

    private static bool TryFindContainingElementList(
        LadderRung rung,
        LadderElement target,
        out List<LadderElement> containingList)
    {
        if (rung.Elements.Contains(target))
        {
            containingList = rung.Elements;
            return true;
        }

        foreach (var element in rung.Elements)
        {
            if (TryFindInBranches(element, target, out containingList))
            {
                return true;
            }
        }

        containingList = null!;
        return false;
    }

    private static bool TryFindInBranches(
        LadderElement owner,
        LadderElement target,
        out List<LadderElement> containingList)
    {
        foreach (var branch in owner.ParallelBranches)
        {
            if (branch.Elements.Contains(target))
            {
                containingList = branch.Elements;
                return true;
            }

            foreach (var element in branch.Elements)
            {
                if (TryFindInBranches(element, target, out containingList))
                {
                    return true;
                }
            }
        }

        containingList = null!;
        return false;
    }

    private static void RemoveEmptyBranches(IEnumerable<LadderElement> elements)
    {
        foreach (var element in elements)
        {
            element.ParallelBranches.RemoveAll(branch => branch.Elements.Count == 0);
            foreach (var branch in element.ParallelBranches)
            {
                RemoveEmptyBranches(branch.Elements);
            }
        }
    }

    private void DeleteSelectedRung_Click(object sender, RoutedEventArgs e) => DeleteSelectedRung();

    private void DeleteSelectedRung()
    {
        if (_selectedRung is null)
        {
            return;
        }

        var oldIndex = _project.Rungs.IndexOf(_selectedRung);
        SaveUndoPoint();
        _project.Rungs.Remove(_selectedRung);
        _selectedRung = _project.Rungs.Count == 0
            ? null
            : _project.Rungs[Math.Clamp(oldIndex, 0, _project.Rungs.Count - 1)];
        _selectedElement = null;
        MarkDirty(T("RungDeleted"));
        RefreshAll();
    }

    private void ApplyProperties_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null)
        {
            return;
        }

        var name = ElementNameBox.Text.Trim();
        var address = ElementAddressBox.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(address))
        {
            MessageBox.Show(T("RequiredFields"), "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        double? newPresetMilliseconds = null;
        if (IsTimerKind(_selectedElement.Kind))
        {
            var presetText = TimerPresetBox.Text.Trim();
            var validPreset = double.TryParse(presetText, NumberStyles.Float, CultureInfo.CurrentCulture, out var presetSeconds) ||
                              double.TryParse(presetText.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out presetSeconds);
            if (!validPreset || presetSeconds < 0.1 || presetSeconds > 3600)
            {
                MessageBox.Show(T("TimerPresetInvalid"), "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            newPresetMilliseconds = presetSeconds * 1000;
        }

        var changed = !string.Equals(_selectedElement.Name, name, StringComparison.Ordinal) ||
                      !string.Equals(_selectedElement.Address, address, StringComparison.OrdinalIgnoreCase) ||
                      (newPresetMilliseconds is double newPreset &&
                       Math.Abs(_selectedElement.PresetMilliseconds - newPreset) > 0.001);
        if (!changed)
        {
            return;
        }

        SaveUndoPoint();
        if (newPresetMilliseconds is double presetMilliseconds)
        {
            _selectedElement.PresetMilliseconds = presetMilliseconds;
            var timerKey = SignalKey(_selectedElement);
            if (_timerRuntimeStates.TryGetValue(timerKey, out var runtime))
            {
                runtime.Input = false;
                runtime.Done = false;
                runtime.ElapsedMilliseconds = 0;
            }
            _timerDoneStates[timerKey] = false;
            _lastTimerUpdateUtc = DateTime.UtcNow;
        }

        _selectedElement.Name = name;
        _selectedElement.Address = address;
        MarkDirty(T("PropertiesUpdated"));
        RefreshAll();
    }

    private void ContactStateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedElement is null ||
            !IsManualContactKind(_selectedElement.Kind) ||
            !_simulationRunning ||
            IsOutputLinkedContact(_selectedElement) ||
            IsSensorLinkedContact(_selectedElement) ||
            IsTimerLinkedContact(_selectedElement))
        {
            return;
        }

        SetInputState(_selectedElement.Address, !_selectedElement.InputState);
        FooterStatusText.Text = TF("InputChangedStatus", _selectedElement.Address, _selectedElement.InputState ? "1 / HIGH" : "0 / LOW");
        RefreshAll();
    }

    private void CodeType_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded)
        {
            UpdateGeneratedCode();
        }
    }

    private bool IsStructuredText => StCodeRadio.IsChecked == true;

    private void UpdateGeneratedCode()
    {
        CodeBox.Text = IsStructuredText ? GenerateStructuredText() : GenerateArduinoCode();
        CodeFileNameText.Text = IsStructuredText ? "main.st" : "main.ino";
    }

    private string GenerateStructuredText()
    {
        var outputs = UniqueSignals(outputs: true);
        var timers = UniqueTimers();
        var outputKeys = outputs.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var timerKeys = timers.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allContacts = UniqueSignals(outputs: false);
        var physicalContacts = allContacts
            .Where(contact => !outputKeys.Contains(SignalKey(contact)) && !timerKeys.Contains(SignalKey(contact)))
            .ToList();
        var identifiers = BuildIdentifierMap(timers.Concat(outputs).Concat(allContacts));
        var builder = new StringBuilder();
        builder.AppendLine("PROGRAM Main");
        builder.AppendLine("VAR");

        foreach (var contact in physicalContacts)
        {
            builder.AppendLine($"    {identifiers[SignalKey(contact)]} AT {ToStAddress(contact.Address, true)} : BOOL;");
        }
        foreach (var output in outputs)
        {
            builder.AppendLine($"    {identifiers[SignalKey(output)]} AT {ToStAddress(output.Address, false)} : BOOL;");
        }
        foreach (var timer in timers)
        {
            builder.AppendLine($"    {identifiers[SignalKey(timer)]} : TON;");
        }

        builder.AppendLine("END_VAR");
        builder.AppendLine();

        foreach (var timer in timers)
        {
            var expressions = _project.Rungs
                .Where(rung => EnumerateElements(rung).Any(item => IsTimerKind(item.Kind) && SameSignal(item, timer)))
                .Select(rung => BuildStRungExpression(rung, identifiers, timerKeys))
                .ToList();
            var expression = expressions.Count == 0 ? "FALSE" : string.Join(" OR ", expressions.Select(item => $"({item})"));
            var presetMilliseconds = (long)Math.Round(Math.Clamp(timer.PresetMilliseconds, 100, 3_600_000));
            builder.AppendLine($"(* TON {timer.Address} · {timer.Name} *)");
            builder.AppendLine($"{identifiers[SignalKey(timer)]}(IN := {expression}, PT := T#{presetMilliseconds}ms);");
            builder.AppendLine();
        }

        if (outputs.Count == 0)
        {
            builder.AppendLine("(* No output has been added yet. *)");
        }
        else
        {
            foreach (var output in outputs)
            {
                var expressions = _project.Rungs
                    .Where(rung => EnumerateElements(rung).Any(item => IsOutputKind(item.Kind) && SameSignal(item, output)))
                    .Select(rung => BuildStRungExpression(rung, identifiers, timerKeys))
                    .ToList();
                var expression = expressions.Count == 0 ? "FALSE" : string.Join(" OR ", expressions.Select(item => $"({item})"));
                builder.AppendLine($"(* Output {output.Address} · {output.Name} *)");
                builder.AppendLine($"{identifiers[SignalKey(output)]} := {expression};");
                builder.AppendLine();
            }
        }

        builder.AppendLine("END_PROGRAM");
        return builder.ToString();
    }

    private string BuildStRungExpression(
        LadderRung rung,
        IReadOnlyDictionary<string, string> identifiers,
        IReadOnlySet<string> timerKeys)
    {
        var contacts = rung.Elements.Where(item => IsContactKind(item.Kind)).ToList();
        if (contacts.Count == 0)
        {
            return "TRUE";
        }

        return string.Join(" AND ", contacts.Select(contact => BuildStContactStageExpression(contact, identifiers, timerKeys)));
    }

    private static string BuildStContactStageExpression(
        LadderElement contact,
        IReadOnlyDictionary<string, string> identifiers,
        IReadOnlySet<string> timerKeys)
    {
        var key = SignalKey(contact);
        var identifier = identifiers[key];
        var signal = timerKeys.Contains(key) ? $"{identifier}.Q" : identifier;
        var primary = IsNormallyClosedContact(contact.Kind) ? $"NOT {signal}" : signal;
        var paths = new List<string> { primary };
        foreach (var branch in contact.ParallelBranches)
        {
            var branchContacts = branch.Elements.Where(element => IsContactKind(element.Kind)).ToList();
            if (branchContacts.Count > 0)
            {
                paths.Add(string.Join(" AND ", branchContacts.Select(element =>
                    BuildStContactStageExpression(element, identifiers, timerKeys))));
            }
        }

        return paths.Count == 1 ? primary : $"({string.Join(" OR ", paths.Select(path => $"({path})"))})";
    }

    private string GenerateArduinoCode()
    {
        var outputs = UniqueSignals(outputs: true);
        var timers = UniqueTimers();
        var outputKeys = outputs.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var timerKeys = timers.Select(SignalKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allContacts = UniqueSignals(outputs: false);
        var physicalContacts = allContacts
            .Where(contact => !outputKeys.Contains(SignalKey(contact)) && !timerKeys.Contains(SignalKey(contact)))
            .ToList();
        var identifiers = BuildIdentifierMap(timers.Concat(outputs).Concat(allContacts));
        var outputStartPin = Math.Max(8, 2 + physicalContacts.Count);
        var builder = new StringBuilder();

        for (var index = 0; index < physicalContacts.Count; index++)
        {
            var id = identifiers[SignalKey(physicalContacts[index])];
            builder.AppendLine($"const int {id}_PIN = {index + 2};");
        }
        for (var index = 0; index < outputs.Count; index++)
        {
            var id = identifiers[SignalKey(outputs[index])];
            builder.AppendLine($"const int {id}_PIN = {outputStartPin + index};");
        }
        if (outputs.Count > 0)
        {
            builder.AppendLine();
            foreach (var output in outputs)
            {
                builder.AppendLine($"bool {identifiers[SignalKey(output)]} = false;");
            }
        }
        if (timers.Count > 0)
        {
            builder.AppendLine();
            foreach (var timer in timers)
            {
                var id = identifiers[SignalKey(timer)];
                builder.AppendLine($"bool {id}_Q = false;");
                builder.AppendLine($"bool {id}_timing = false;");
                builder.AppendLine($"unsigned long {id}_startedAt = 0;");
            }
        }

        builder.AppendLine();
        builder.AppendLine("void setup() {");
        foreach (var contact in physicalContacts)
        {
            builder.AppendLine($"  pinMode({identifiers[SignalKey(contact)]}_PIN, INPUT_PULLUP);");
        }
        foreach (var output in outputs)
        {
            builder.AppendLine($"  pinMode({identifiers[SignalKey(output)]}_PIN, OUTPUT);");
        }
        builder.AppendLine("}");
        builder.AppendLine();
        builder.AppendLine("void loop() {");
        foreach (var contact in physicalContacts)
        {
            var id = identifiers[SignalKey(contact)];
            builder.AppendLine($"  bool {id} = digitalRead({id}_PIN) == LOW;");
        }
        if (physicalContacts.Count > 0)
        {
            builder.AppendLine();
        }
        foreach (var timer in timers)
        {
            var expressions = _project.Rungs
                .Where(rung => EnumerateElements(rung).Any(item => IsTimerKind(item.Kind) && SameSignal(item, timer)))
                .Select(rung => BuildArduinoRungExpression(rung, identifiers, timerKeys))
                .ToList();
            var expression = expressions.Count == 0 ? "false" : string.Join(" || ", expressions.Select(item => $"({item})"));
            var id = identifiers[SignalKey(timer)];
            var presetMilliseconds = (long)Math.Round(Math.Clamp(timer.PresetMilliseconds, 100, 3_600_000));
            builder.AppendLine($"  bool {id}_IN = {expression};");
            builder.AppendLine($"  if (!{id}_IN) {{ {id}_timing = false; {id}_Q = false; }}");
            builder.AppendLine($"  else if (!{id}_timing) {{ {id}_timing = true; {id}_startedAt = millis(); }}");
            builder.AppendLine($"  else if (millis() - {id}_startedAt >= {presetMilliseconds}UL) {{ {id}_Q = true; }}");
            builder.AppendLine();
        }
        foreach (var output in outputs)
        {
            var expressions = _project.Rungs
                .Where(rung => EnumerateElements(rung).Any(item => IsOutputKind(item.Kind) && SameSignal(item, output)))
                .Select(rung => BuildArduinoRungExpression(rung, identifiers, timerKeys))
                .ToList();
            var expression = expressions.Count == 0 ? "false" : string.Join(" || ", expressions.Select(item => $"({item})"));
            var id = identifiers[SignalKey(output)];
            builder.AppendLine($"  {id} = {expression};");
            builder.AppendLine($"  digitalWrite({id}_PIN, {id} ? HIGH : LOW);");
        }
        if (outputs.Count == 0)
        {
            builder.AppendLine("  // No output has been added yet.");
        }
        builder.AppendLine("}");
        return builder.ToString();
    }

    private string BuildArduinoRungExpression(
        LadderRung rung,
        IReadOnlyDictionary<string, string> identifiers,
        IReadOnlySet<string> timerKeys)
    {
        var contacts = rung.Elements.Where(item => IsContactKind(item.Kind)).ToList();
        if (contacts.Count == 0)
        {
            return "true";
        }

        return string.Join(" && ", contacts.Select(contact => BuildArduinoContactStageExpression(contact, identifiers, timerKeys)));
    }

    private static string BuildArduinoContactStageExpression(
        LadderElement contact,
        IReadOnlyDictionary<string, string> identifiers,
        IReadOnlySet<string> timerKeys)
    {
        var key = SignalKey(contact);
        var identifier = identifiers[key];
        var signal = timerKeys.Contains(key) ? $"{identifier}_Q" : identifier;
        var primary = IsNormallyClosedContact(contact.Kind) ? $"!{signal}" : signal;
        var paths = new List<string> { primary };
        foreach (var branch in contact.ParallelBranches)
        {
            var branchContacts = branch.Elements.Where(element => IsContactKind(element.Kind)).ToList();
            if (branchContacts.Count > 0)
            {
                paths.Add(string.Join(" && ", branchContacts.Select(element =>
                    BuildArduinoContactStageExpression(element, identifiers, timerKeys))));
            }
        }

        return paths.Count == 1 ? primary : $"({string.Join(" || ", paths.Select(path => $"({path})"))})";
    }

    private List<LadderElement> UniqueSignals(bool outputs)
    {
        return EnumerateProjectElements()
            .Where(element => outputs ? IsOutputKind(element.Kind) : IsContactKind(element.Kind))
            .GroupBy(SignalKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    private List<LadderElement> UniqueTimers()
    {
        return EnumerateProjectElements()
            .Where(element => IsTimerKind(element.Kind))
            .GroupBy(SignalKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    private static string SignalKey(LadderElement element) => element.Address.Trim().ToUpperInvariant();

    private static Dictionary<string, string> BuildIdentifierMap(IEnumerable<LadderElement> elements)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in elements)
        {
            var key = SignalKey(element);
            if (result.ContainsKey(key))
            {
                continue;
            }

            var baseName = SanitizeIdentifier(element.Name);
            var candidate = baseName;
            var suffix = 2;
            while (!used.Add(candidate))
            {
                candidate = $"{baseName}_{suffix++}";
            }
            result[key] = candidate;
        }
        return result;
    }

    private static string SanitizeIdentifier(string value)
    {
        var normalized = Regex.Replace(value.Trim().ToUpperInvariant(), "[^A-Z0-9_]", "_");
        normalized = Regex.Replace(normalized, "_+", "_").Trim('_');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            normalized = "SIGNAL";
        }
        if (char.IsDigit(normalized[0]))
        {
            normalized = $"S_{normalized}";
        }
        return normalized;
    }

    private static string ToStAddress(string address, bool input)
    {
        var normalized = address.Trim().ToUpperInvariant();
        var match = Regex.Match(normalized, "^[IQ](?<value>[0-9]+(?:\\.[0-9]+)?)$");
        if (match.Success)
        {
            return $"%{(input ? "IX" : "QX")}{match.Groups["value"].Value}";
        }
        return normalized.StartsWith('%') ? normalized : $"%{normalized}";
    }

    private async void CopyCode_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(CodeBox.Text);
            if (sender is Button button)
            {
                var oldContent = button.Content;
                button.Content = T("Copied");
                await Task.Delay(1200);
                button.Content = oldContent;
            }
        }
        catch (Exception exception)
        {
            MessageBox.Show($"{T("CodeCopyFailed")}\n\n{exception.Message}", "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void SaveCode_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = T("SaveGeneratedCode"),
            FileName = IsStructuredText ? "main.st" : "main.ino",
            DefaultExt = IsStructuredText ? ".st" : ".ino",
            Filter = IsStructuredText
                ? $"Structured Text (*.st)|*.st|{T("AllFiles")}"
                : $"Arduino C (*.ino)|*.ino|{T("AllFiles")}",
        };
        if (dialog.ShowDialog(this) == true)
        {
            File.WriteAllText(dialog.FileName, CodeBox.Text, new UTF8Encoding(false));
            FooterStatusText.Text = T("CodeSaved");
        }
    }

    private void NewProject_Click(object sender, RoutedEventArgs e)
    {
        if (_isDirty && !ConfirmDiscardChanges(T("NewProjectQuestion")))
        {
            return;
        }

        _project = CreateStarterProject();
        _project.Title = T("UntitledProject");
        _currentProjectPath = null;
        _isDirty = true;
        _selectedRung = _project.Rungs.First();
        _selectedElement = _selectedRung.Elements.First();
        ClearUndoHistory();
        FooterStatusText.Text = T("NewProjectCreated");
        RefreshAll();
    }

    private void OpenProject_Click(object sender, RoutedEventArgs e)
    {
        if (_isDirty && !ConfirmDiscardChanges(T("OpenProjectQuestion")))
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = T("OpenLadderProject"),
            Filter = "LADDER.KSE projesi (*.ladder.json)|*.ladder.json|JSON (*.json)|*.json",
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            var loaded = JsonSerializer.Deserialize<LadderProject>(File.ReadAllText(dialog.FileName), ProjectJsonOptions);
            if (loaded is null)
            {
                throw new InvalidDataException(T("InvalidProject"));
            }
            loaded.Rungs ??= [];
            foreach (var rung in loaded.Rungs)
            {
                rung.Elements ??= [];
                NormalizeElementCollections(rung.Elements);
            }
            _project = loaded;
            _currentProjectPath = dialog.FileName;
            _project.Title = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(dialog.FileName));
            _isDirty = false;
            _selectedRung = _project.Rungs.FirstOrDefault();
            _selectedElement = _selectedRung?.Elements.FirstOrDefault();
            ClearUndoHistory();
            FooterStatusText.Text = T("ProjectOpened");
            RefreshAll();
        }
        catch (Exception exception)
        {
            MessageBox.Show($"{T("ProjectOpenFailed")}\n\n{exception.Message}", "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void SaveProject_Click(object sender, RoutedEventArgs e) => SaveProject();

    private static void NormalizeElementCollections(IEnumerable<LadderElement> elements)
    {
        foreach (var element in elements)
        {
            if (IsTimerKind(element.Kind) && element.PresetMilliseconds <= 0)
            {
                element.PresetMilliseconds = 3000;
            }
            element.ParallelBranches ??= [];
            foreach (var branch in element.ParallelBranches)
            {
                branch.Elements ??= [];
                NormalizeElementCollections(branch.Elements);
            }
        }
    }

    private bool SaveProject()
    {
        if (string.IsNullOrWhiteSpace(_currentProjectPath))
        {
            var dialog = new SaveFileDialog
            {
                Title = T("SaveLadderProject"),
                FileName = _language == "tr" ? "ladder-projem.ladder.json" : "my-ladder-project.ladder.json",
                DefaultExt = ".ladder.json",
                Filter = "LADDER.KSE projesi (*.ladder.json)|*.ladder.json|JSON (*.json)|*.json",
                AddExtension = true,
            };
            if (dialog.ShowDialog(this) != true)
            {
                return false;
            }
            _currentProjectPath = dialog.FileName;
        }

        try
        {
            _project.Title = Path.GetFileNameWithoutExtension(Path.GetFileNameWithoutExtension(_currentProjectPath));
            File.WriteAllText(_currentProjectPath, JsonSerializer.Serialize(_project, ProjectJsonOptions), new UTF8Encoding(false));
            _isDirty = false;
            FooterStatusText.Text = T("ProjectSaved");
            UpdateHeader();
            return true;
        }
        catch (Exception exception)
        {
            MessageBox.Show($"{T("ProjectSaveFailed")}\n\n{exception.Message}", "LADDER.KSE", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private bool ConfirmDiscardChanges(string question)
    {
        var result = MessageBox.Show(
            $"{question}\n\n{T("UnsavedPrompt")}",
            "LADDER.KSE",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        return result switch
        {
            MessageBoxResult.Yes => SaveProject(),
            MessageBoxResult.No => true,
            _ => false,
        };
    }
}
