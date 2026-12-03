using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows.Input;
using ZeroCue.DataProbe.Models;
using ZeroCue.DataProbe.Services;

namespace ZeroCue.DataProbe.ViewModels
{
    /// <summary>
    /// The button selected on the mapping diagram, with its five gestures. It reads the mapping
    /// groups the main view model already builds and edits them through its existing commands.
    /// </summary>
    public sealed class MappingInspectorViewModel : ViewModelBase
    {
        private readonly MainViewModel _main;
        private static readonly TimeSpan DoubleClickTime = TimeSpan.FromMilliseconds(450);
        private readonly Stopwatch _sinceLastClick = new();
        private AdvancedMappingItem? _item;

        public MappingInspectorViewModel(MainViewModel main)
        {
            _main = main;
            EditGestureCommand = new RelayCommand<InspectorGesture>(Edit);
            RemoveGestureCommand = new RelayCommand<InspectorGesture>(Remove);
            ClearSelectionCommand = new RelayCommand(() => Select(string.Empty));
            _main.PropertyChanged += (_, e) =>
            {
                // Raised after every mapping refresh and whenever the edited layer changes.
                if (e.PropertyName == nameof(MainViewModel.VisibleAdvancedMappingGroups))
                {
                    Rebuild();
                }
            };
        }

        public ICommand EditGestureCommand { get; }
        public ICommand RemoveGestureCommand { get; }
        public ICommand ClearSelectionCommand { get; }

        public string SelectedSource { get; private set; } = string.Empty;
        public bool HasSelection => _item != null;
        public AdvancedMappingItem? Item => _item;
        public ObservableCollection<InspectorGesture> Gestures { get; } = new();

        public void Select(string? sourceName)
        {
            SelectedSource = NormalizeSource(sourceName);
            if (SelectedSource.Length > 0 && !_main.HasVisibleAdvancedMappings)
            {
                _main.RefreshAdvancedMappingsCommand.Execute(null);
            }

            Rebuild();
            OnPropertyChanged(nameof(SelectedSource));
        }

        /// <summary>A click on the diagram selects; a second quick click on the same button edits it.</summary>
        public void Click(string? sourceName)
        {
            var isSecondClick = _sinceLastClick.IsRunning
                && _sinceLastClick.Elapsed < DoubleClickTime
                && HasSelection
                && NormalizeSource(sourceName) == SelectedSource;
            if (isSecondClick)
            {
                _sinceLastClick.Reset();
                EditPrimary();
                return;
            }

            Select(sourceName);
            _sinceLastClick.Restart();
        }

        private void EditPrimary()
        {
            var primary = Gestures.FirstOrDefault();
            if (primary != null)
            {
                Edit(primary);
            }
        }

        /// <summary>The diagram uses the output name of some buttons; the mapping groups use the short one.</summary>
        internal static string NormalizeSource(string? name) => name switch
        {
            null => string.Empty,
            "LeftThumb" => "L3",
            "RightThumb" => "R3",
            "LeftShoulder" => "LB",
            "RightShoulder" => "RB",
            "LeftTrigger" => "LT",
            "RightTrigger" => "RT",
            _ => name
        };

        private void Rebuild()
        {
            _item = SelectedSource.Length == 0
                ? null
                : _main.VisibleAdvancedMappingGroups
                    .SelectMany(group => group.Items)
                    .FirstOrDefault(item => item.SourceName == SelectedSource);

            Gestures.Clear();
            if (_item != null)
            {
                foreach (var gesture in BuildGestures(_item))
                {
                    Gestures.Add(gesture);
                }
            }

            OnPropertyChanged(nameof(Item));
            OnPropertyChanged(nameof(HasSelection));
        }

        internal static IEnumerable<InspectorGesture> BuildGestures(AdvancedMappingItem item)
        {
            var slots = new (string Type, string LabelKey, string Icon, bool CanAdd)[]
            {
                (RemapGestureTypes.Simple, "PrimaryAction", "GestureTap", true),
                (RemapGestureTypes.DoubleTap, "DoubleTap", "GestureDoubleTap", item.CanAddDoubleTap),
                (RemapGestureTypes.Hold, "Hold", "GestureTapHold", item.CanAddHold),
                (RemapGestureTypes.PressStart, "PressStart", "ArrowDownBoldCircleOutline", item.CanAddPressStart),
                (RemapGestureTypes.PressRelease, "PressRelease", "ArrowUpBoldCircleOutline", item.CanAddPressRelease)
            };

            foreach (var slot in slots)
            {
                var command = item.Commands.FirstOrDefault(candidate => candidate.GestureType == slot.Type);

                // A Shift modifier button has no other gestures, and some targets exclude a gesture.
                if (command == null && (item.IsShiftModifier || !slot.CanAdd))
                {
                    continue;
                }

                yield return new InspectorGesture(slot.Type, LocalizationService.Get(slot.LabelKey), slot.Icon, command);
            }
        }

        private void Edit(InspectorGesture gesture)
        {
            if (gesture == null || _item == null)
            {
                return;
            }

            if (gesture.Command != null)
            {
                _main.OpenDetailsRemapCommand.Execute(gesture.Command);
                return;
            }

            var add = gesture.GestureType switch
            {
                RemapGestureTypes.DoubleTap => _main.AddDetailsDoubleTapCommand,
                RemapGestureTypes.Hold => _main.AddDetailsHoldCommand,
                RemapGestureTypes.PressStart => _main.AddDetailsPressStartCommand,
                RemapGestureTypes.PressRelease => _main.AddDetailsPressReleaseCommand,
                _ => null
            };
            add?.Execute(_item);
        }

        private void Remove(InspectorGesture gesture)
        {
            if (gesture?.Command != null)
            {
                _main.RemoveDetailsRemapGestureCommand.Execute(gesture.Command);
            }
        }
    }

    public sealed class InspectorGesture
    {
        public InspectorGesture(string gestureType, string label, string iconKind, AdvancedMappingCommand? command)
        {
            GestureType = gestureType;
            Label = label;
            IconKind = iconKind;
            Command = command;
        }

        public string GestureType { get; }
        public string Label { get; }
        public string IconKind { get; }
        public AdvancedMappingCommand? Command { get; }
        public bool IsAssigned => Command?.HasTargetContent == true;
        public bool IsEmpty => !IsAssigned;
        public bool CanRemove => Command?.CanRemove == true;
    }
}
