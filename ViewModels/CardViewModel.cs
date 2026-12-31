using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarea.Helpers;
using Tarea.Models;
using Tarea.Services;

namespace Tarea.ViewModels 
{ 
    public partial class CardViewModel : ObservableObject
    {
        private readonly Card _card;
        private readonly DataService _dataService;
        private readonly Action _refreshParent;
        private CardType _cardType;
        private readonly Func<string, CardViewModel?>? _findCardById;

        private readonly Func<string, Task<bool>>? _confirmAction;
        private bool _isDropIndicatorAtEnd;


        [ObservableProperty]
        private bool _isDatePickerOpen;
        
        [ObservableProperty]
        private bool _isTemaPickerOpen;

        [ObservableProperty]
        private ObservableCollection<CardNoteViewModel> _notes = new();

        [ObservableProperty]
        private bool _isAddingNote;

        [ObservableProperty]
        private bool _isEditingTitle;

        [ObservableProperty]
        private string _editTitleText = string.Empty;

        [ObservableProperty]
        private string _newNoteText = string.Empty;

        [ObservableProperty]
        private bool _isHidden;

        partial void OnIsHiddenChanged(bool value) => _dataService.SetCardHidden(_card.Id, value);

        public bool CanHide => _card.Status == CardStatus.Done;

        [ObservableProperty]
        private bool _isHideAnimating;

        [ObservableProperty]
        private double _dragOpacity = 1.0;

        public Action<CardViewModel>? AnimateHideAction { get; set; }

        public string Id => _card.Id;
        public string Title => _card.Title;
        public CardStatus Status => _card.Status;
        public CardUrgency Urgency => _card.Urgency;
        public int Order => _card.Order;
        public bool HasDueDate => _card.DueDate.HasValue;
        public DateTime? CompletedAtRaw => _card.CompletedAt;
        public int CardWidth => _dataService.Settings.CardWidth;
        public int CardHeight => _dataService.Settings.CardHeight;
        public bool ShowStatus => _cardType.ShowStatus;
        public bool ShowUrgency => _cardType.ShowUrgency;
        public bool ShowDueDate => _cardType.ShowDueDate;
        public bool ShowTitle => _cardType.ShowTitle;
        public bool IsStatusStatic => _cardType.IsStatusStatic;

        // What the badge shows: the locked status for static types, otherwise the card's own
        private string DisplayStatusId =>
            _cardType.IsStatusStatic
            && _dataService.GetAllStatuses().Any(s => s.Id == _cardType.StaticStatusId)
                ? _cardType.StaticStatusId!
                : DataService.GetStatusId(_card);

        public string StaticStatusLabel => _dataService.GetStatusLabel(DisplayStatusId);

        public IBrush StatusBrush =>
            StatusBrushes.For(DisplayStatusId, _dataService.Settings.CustomStatuses);

        public string CardTypeName => _cardType.Name;
        public List<CardType> AvailableCardTypes => _dataService.Settings.CardTypes;

        // --- tema ----------------------------
        public string? TemaId => _card.TemaId;

        public string TemaDisplay
        {
            get
            {
                if (_card.TemaId == null)
                    return "none";

                var room = _dataService.Rooms.FirstOrDefault(r => r.Id == _card.RoomId);
                var tema = room?.Temas?.FirstOrDefault(t => t.Id == _card.TemaId);
                return tema?.Title ?? "none";
            }
        }

        public ObservableCollection<TemaOption> AvailableTemas
        {
            get
            {
                var options = new ObservableCollection<TemaOption>();
                options.Add(new TemaOption(null, "none"));
                foreach (var tema in _dataService.GetTemasForRoom(_card.RoomId))
                    options.Add(new TemaOption(tema.Id, tema.Title));
                return options;
            }
        }

        public string DueDateDisplay => _card.DueDate.HasValue
            ? _card.DueDate.Value.ToString("MMM dd")
            : "no due date";

        public string DueDateBrushKey => IsPastDue ? "OrangeBrush"
            : IsDueDateWarning ? "YellowBrush"
            : "MutedBrush";

        public bool IsDueDateWarning
        {
            get
            {
                if (!_card.DueDate.HasValue)
                    return false;
                var daysUntil = (_card.DueDate.Value - DateTime.Today).TotalDays;
                return daysUntil <= _dataService.Settings.DueDateWarningDays;
            }
        }

        public bool IsPastDue
        {
            get
            {
                if (!_card.DueDate.HasValue)
                    return false;

                return _card.DueDate.Value.Date < DateTime.Today;
            }
        }

        public DateTime SelectedDate
        {
            get => _card.DueDate ?? DateTime.Today;
            set
            {
                _dataService.UpdateCard(_card.Id, dueDate: value);
                _card.DueDate = value;
                OnPropertyChanged(nameof(SelectedDate));
                OnPropertyChanged(nameof(DueDateDisplay));
                OnPropertyChanged(nameof(HasDueDate));
                OnPropertyChanged(nameof(IsDueDateWarning));
                OnPropertyChanged(nameof(DueDateBrushKey));
                OnPropertyChanged(nameof(IsPastDue));
                IsDatePickerOpen = false;
            }
        }

        public string CompletedAtDisplay => _card.CompletedAt.HasValue
            ? $"done {_card.CompletedAt.Value:MMM dd, h:mm tt}"
            : "";

        public string CompletedTooltip => _card.CompletedAt.HasValue
            ? $"{Title}\ndone {_card.CompletedAt.Value:MMM dd, h:mm tt}"
            : Title;

        public string UrgencyLabel => _card.Urgency switch
        {
            CardUrgency.Low => "LOW",
            CardUrgency.Medium => "MED",
            CardUrgency.High => "HIGH",
            _ => "-----"
        };

        public string StatusLabel => _dataService.GetStatusLabel(DataService.GetStatusId(_card));

        public bool IsDropIndicatorAtEnd
        {
            get => _isDropIndicatorAtEnd;
            set => SetProperty(ref _isDropIndicatorAtEnd, value);
        }

        public string CardTypeId
        {
            get => _card.CardTypeId;
            set
            {
                if (_card.CardTypeId == value)
                    return;

                _card.CardTypeId = value;
                _dataService.UpdateCard(_card.Id, cardTypeId: value);
                _cardType = _dataService.GetCardType(value) ?? CardType.CreateTask();

                OnPropertyChanged(nameof(CardTypeId));
                OnPropertyChanged(nameof(CardTypeName));
                OnPropertyChanged(nameof(StatusBrush));
                OnPropertyChanged(nameof(ShowStatus));
                OnPropertyChanged(nameof(ShowUrgency));
                OnPropertyChanged(nameof(ShowDueDate));
                OnPropertyChanged(nameof(ShowTitle));
                OnPropertyChanged(nameof(IsStatusStatic));
                OnPropertyChanged(nameof(StaticStatusLabel));
            }
        }

        public CardType? SelectedCardType
        {
            get => _cardType;
            set
            {
                if (value == null || value == _cardType)
                    return;

                CardTypeId = value.Id;
                OnPropertyChanged(nameof(SelectedCardType));
            }
        }

        public CardViewModel(Card card, DataService dataService, Action refreshParent,
            Func<string, Task<bool>>? confirmAction = null, Func<string, CardViewModel?>? findCardById = null)
        {
            _card = card;
            _isHidden = card.IsHidden == true;
            _dataService = dataService;
            _refreshParent = refreshParent;
            _confirmAction = confirmAction;
            _findCardById = findCardById;
            _cardType = dataService.GetCardType(card.CardTypeId) ?? CardType.CreateTask();

            foreach (var note in card.Notes.OrderBy(n => n.Order))
            {
                Notes.Add(new CardNoteViewModel(note, dataService, card.Id, RefreshNotes));
            }
        }


        // ── Status Cycling ─────────────────────────────────────────
        [RelayCommand]
        private void CycleStatus()
        {
            if (_cardType.IsStatusStatic)
                return;

            _dataService.SetCardStatus(_card.Id, _dataService.GetNextStatusId(_card));
            var next = _card.Status;

            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(CanHide));
            OnPropertyChanged(nameof(StatusLabel));
            OnPropertyChanged(nameof(StaticStatusLabel));
            OnPropertyChanged(nameof(StatusBrush));
            OnPropertyChanged(nameof(CompletedAtDisplay));
            OnPropertyChanged(nameof(CompletedTooltip));
            OnPropertyChanged(nameof(CompletedAtRaw));

            // If cycling away from Done, make sure it's visible again
            if (next != CardStatus.Done)
            {
                IsHidden = false;
            }

            _refreshParent();

            // Auto-hide on complete (after refresh so the new instance exists)
            if (next == CardStatus.Done && _dataService.Settings.HideOnComplete)
            {
                var cardId = _card.Id;
                var delaySeconds = _dataService.Settings.HideOnCompleteDelay;

                // Subtract animation duration so total time matches the setting
                int animDuration = 900; // pulse (600ms) + fade (300ms)
                int timerDelayMs = Math.Max(0, (delaySeconds * 1000) - animDuration);

                // Save the flag even if you've left the room, then animate if the card is on screen
                void HideIfStillDone()
                {
                    if (_dataService.GetCard(cardId)?.Status != CardStatus.Done)
                        return;

                    var current = _findCardById?.Invoke(cardId);
                    _dataService.SetCardHidden(cardId, true);

                    if (current == null)
                        return;

                    if (current.AnimateHideAction != null)
                        current.AnimateHideAction(current);
                    else
                        current.IsHidden = true;
                }

                if (timerDelayMs <= 0)
                {
                    HideIfStillDone();
                }
                else
                {
                    var timer = new DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(timerDelayMs)
                    };
                    timer.Tick += (s, e) =>
                    {
                        timer.Stop();
                        HideIfStillDone();
                    };
                    timer.Start();
                }
            }
        }

        [RelayCommand]
        private void CycleUrgency()
        {
            var next = _card.Urgency switch
            {
                CardUrgency.None => CardUrgency.Low,
                CardUrgency.Low => CardUrgency.Medium,
                CardUrgency.Medium => CardUrgency.High,
                CardUrgency.High => CardUrgency.None,
                _ => CardUrgency.None
            };

            _dataService.UpdateCard(_card.Id, urgency: next);
            OnPropertyChanged(nameof(Urgency));
            OnPropertyChanged(nameof(UrgencyLabel));
        }

        [RelayCommand]
        private void ToggleDatePicker()
        {
            IsDatePickerOpen = !IsDatePickerOpen;
        }
        
        [RelayCommand]
        private void ToggleTemaPicker()
        {
            IsTemaPickerOpen = !IsTemaPickerOpen;
        }

        [RelayCommand]
        private void ClearDueDate()
        {
            _dataService.UpdateCard(_card.Id, clearDueDate: true);
            _card.DueDate = null;
            OnPropertyChanged(nameof(DueDateDisplay));
            OnPropertyChanged(nameof(HasDueDate));
            OnPropertyChanged(nameof(IsDueDateWarning));
            OnPropertyChanged(nameof(IsPastDue));
            OnPropertyChanged(nameof(DueDateBrushKey));
            IsDatePickerOpen = false;
        }

        public void SetTema(string? temaId)
        {
            if (temaId == null)
                _dataService.UpdateCard(_card.Id, clearTemaId: true);
            else
                _dataService.UpdateCard(_card.Id, temaId: temaId);

            IsTemaPickerOpen = false;
            OnPropertyChanged(nameof(TemaId));
            OnPropertyChanged(nameof(TemaDisplay));
            OnPropertyChanged(nameof(AvailableTemas));
            _refreshParent();
        }

        [RelayCommand]
        private async Task Delete()
        {
            if (_dataService.Settings.ConfirmOnCardDelete)
            {
                if (_confirmAction != null && !await _confirmAction("Delete this card?"))
                    return;
            }

            _dataService.DeleteCard(_card.Id);
            _refreshParent();
        }

        [RelayCommand]
        private void CommitTitleEdit()
        {
            var text = EditTitleText.Trim();
            if (!string.IsNullOrEmpty(text) && text != Title)
            {
                _dataService.UpdateCard(_card.Id, title: text);
            }
            IsEditingTitle = false;
            OnPropertyChanged(nameof(Title));
        }

        [RelayCommand]
        private void CancelTitleEdit()
        {
            IsEditingTitle = false;
        }

        public void StartTitleEdit()
        {
            EditTitleText = Title;
            IsEditingTitle = true;
        }


        // ── Notes ──────────────────────────────────────────────────
        [RelayCommand]
        private void ShowAddNote()
        {
            DeselectAllNotes();
            IsAddingNote = true;
        }

        [RelayCommand]
        private void AddNote()
        {
            var text = NewNoteText.Trim();
            if (string.IsNullOrEmpty(text))
            {
                IsAddingNote = false;
                return;
            }

            _dataService.AddNote(_card.Id, text);
            NewNoteText = string.Empty;
            // Stay open for rapid note entry — user closes with Escape or clicking outside
            RefreshNotes();
        }

        [RelayCommand]
        private void CancelAddNote()
        {
            NewNoteText = string.Empty;
            IsAddingNote = false;
        }

        private void RefreshNotes()
        {
            Notes.Clear();

            var ordered = _card.Notes.OrderBy(n => n.Order).ToList();

            if (_dataService.Settings.AutoSortCrossedOutNotes)
            {
                ordered = ordered
                    .OrderBy(n => n.IsCrossedOut ? 1 : 0)
                    .ThenBy(n => n.Order)
                    .ToList();
            }

            foreach (var note in ordered)
            {
                Notes.Add(new CardNoteViewModel(note, _dataService, _card.Id, RefreshNotes));
            }
        }

        public void ReorderNote(int fromIndex, int toIndex)
        {
            if (fromIndex == toIndex)
                return;

            Notes.Move(fromIndex, toIndex);

            var orderedIds = Notes.Select(n => n.Id).ToList();
            _dataService.ReorderNotes(_card.Id, orderedIds);
        }

        public void DeselectAllNotes(string? exceptId = null)
        {
            foreach (var note in Notes)
            {
                if (note.Id != exceptId)
                    note.Deselect();
            }
        }

        public void AcceptNoteFromOutside(CardNoteViewModel sourceNote, int insertIndex)
        {
            var sourceCardVm = sourceNote.CardId;
            _dataService.MoveNote(sourceCardVm, _card.Id, sourceNote.Id, insertIndex);

            // Refresh both cards
            _refreshParent();
        }

        public void AcceptNoteAtEnd(CardNoteViewModel sourceNote)
        {
            var insertIndex = Notes.Count;
            _dataService.MoveNote(sourceNote.CardId, _card.Id, sourceNote.Id, insertIndex);
            _refreshParent();
        }


    }
}
