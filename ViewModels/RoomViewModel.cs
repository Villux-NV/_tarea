using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tarea.Models;
using Tarea.Services;

namespace Tarea.ViewModels;

public partial class RoomViewModel : ObservableObject
{
    private readonly DataService _dataService;
    private List<CardType> _availableCardTypes = new();

    [ObservableProperty]
    private string _roomId = string.Empty;

    [ObservableProperty]
    private string _roomTitle = string.Empty;

    [ObservableProperty]
    private string _roomColor = string.Empty;

    [ObservableProperty]
    private ObservableCollection<CardViewModel> _cards = new();
    
    [ObservableProperty]
    private ObservableCollection<TemaSectionViewModel> _sections = new();

    [ObservableProperty]
    private string _newCardDescription = string.Empty;

    [ObservableProperty]
    private string _newTemaTitle = string.Empty;

    [ObservableProperty]
    private bool _isAddingTema;

    [ObservableProperty]
    private bool _showCompletedCards;

    [ObservableProperty]
    private string _selectedCardTypeId = "task";

    public Action<CardViewModel>? AnimateHideCard { get; set; }

    public List<CardType> AvailableCardTypes => _availableCardTypes;

    public int CardWidth => _dataService.Settings.CardWidth;
    public int CardHeight => _dataService.Settings.CardHeight;
    public int TodoCardCount => Cards.Count(c => c.Status == CardStatus.Todo);
    public int WipCardCount => Cards.Count(c => c.Status == CardStatus.Wip);
    public int DoneCardCount => Cards.Count(c => c.Status == CardStatus.Done);

    public ObservableCollection<CardViewModel> CompletedCards =>
        new(Cards.Where(c => c.Status == CardStatus.Done)
            .OrderByDescending(c => c.CompletedAtRaw));

    public int CompletedCardCount => Cards.Count(c => c.Status == CardStatus.Done);

    public string ProgressSummary => $"{DoneCardCount} done · {WipCardCount} wip · {TodoCardCount} todo";

    public bool HasTemas => _dataService.GetTemasForRoom(RoomId).Count > 0;

    public ObservableCollection<TemaOption> AvailableTemas { get; } = new();

    public Func<string, Task<bool>>? ConfirmAction { get; set; }

    public CardType? SelectedCardType
    {
        get => _dataService.Settings.CardTypes.FirstOrDefault(t => t.Id == SelectedCardTypeId)
            ?? _dataService.Settings.CardTypes.FirstOrDefault();
        set
        {
            if (value == null || value.Id == SelectedCardTypeId)
                return;

            SelectedCardTypeId = value.Id;
        }
    }


    public RoomViewModel(DataService dataService)
    {
        _dataService = dataService;
    }

    public void LoadRoom(string roomId)
    {
        RoomId = roomId;
        var room = _dataService.Rooms.FirstOrDefault(r => r.Id == roomId);
        if (room == null)
            return;

        RoomTitle = room.Title;
        RoomColor = room.Color;
        OnPropertyChanged(nameof(CardWidth));
        OnPropertyChanged(nameof(CardHeight));

        RefreshCards();
        RefreshCardTypes();
    }


    // ── Cards ─────────────────────────────────────────────────
    internal void RefreshCards()
    {
        Cards.Clear();
        var allCards = _dataService.GetCardsForRoom(RoomId);

        foreach (var card in allCards)
        {
            var vm = new CardViewModel(card, _dataService, RefreshCards, ConfirmAction,
                findCardById: id => Cards.FirstOrDefault(c => c.Id == id));
            vm.AnimateHideAction = AnimateHideCard;

            Cards.Add(vm);
        }

        RebuildSections();

        OnPropertyChanged(nameof(TodoCardCount));
        OnPropertyChanged(nameof(WipCardCount));
        OnPropertyChanged(nameof(DoneCardCount));
        OnPropertyChanged(nameof(CompletedCards));
        OnPropertyChanged(nameof(CompletedCardCount));
        OnPropertyChanged(nameof(ProgressSummary));
        OnPropertyChanged(nameof(HasTemas));
    }

    private void RebuildSections()
    {
        Sections.Clear();
        RefreshAvailableTemas();

        var temas = _dataService.GetTemasForRoom(RoomId);
        bool hasTemas = temas.Count > 0;

        // unassign section - always at top
        var unassignedSection = new TemaSectionViewModel(null, hasTemas);
        foreach (var card in Cards.Where(c => c.TemaId == null).OrderBy(c => c.Order))
        {
            unassignedSection.Cards.Add(card);
        }

        // only show unassigned section if it has cards
        if (unassignedSection.Cards.Count > 0 || hasTemas)
        {
            Sections.Add(unassignedSection);
        }

        // tema section in order
        foreach (var tema in temas)
        {
            var section = new TemaSectionViewModel(tema, hasTemas);
            foreach (var card in Cards.Where(c => c.TemaId == tema.Id).OrderBy(c => c.Order))
            {
                section.Cards.Add(card);
            }
            Sections.Add(section);
        }
    }

    private void RefreshAvailableTemas()
    {
        AvailableTemas.Clear();

        // none option to unassign
        AvailableTemas.Add(new TemaOption(null, "none"));
        foreach (var tema in _dataService.GetTemasForRoom(RoomId))
        {
            AvailableTemas.Add(new TemaOption(tema.Id, tema.Title));
        }
    }

    // ── Card CRUD ────────────────────────────────────────────
    [RelayCommand]
    private void AddCard()
    {
        var title = NewCardDescription.Trim();
        if (string.IsNullOrEmpty(title))
            return;

        _dataService.AddCard(title, RoomId, SelectedCardTypeId);
        NewCardDescription = string.Empty;
        RefreshCards();
    }

    public void ReorderCard(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= Cards.Count ||
            toIndex < 0 || toIndex >= Cards.Count ||
            fromIndex == toIndex)
            return;

        Cards.Move(fromIndex, toIndex);

        var orderedIds = Cards.Select(c => c.Id).ToList();
        _dataService.ReorderCards(RoomId, orderedIds);
        _dataService.Save();
    }

    public void ReorderCardInSection(TemaSectionViewModel section, int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= section.Cards.Count ||
            toIndex < 0 || toIndex >= section.Cards.Count ||
            fromIndex == toIndex)
            return;

        section.Cards.Move(fromIndex, toIndex);

        // build global card order from all sections
        var orderedIds = Sections
            .SelectMany(s => s.Cards.Select(c => c.Id))
            .ToList();


        _dataService.ReorderCards(RoomId, orderedIds);
        _dataService.Save();
    }

    public void PersistCurrentOrder()
    {
        var orderedIds = Sections.SelectMany(s => s.Cards.Select(c => c.Id)).ToList();
        _dataService.ReorderCards(RoomId, orderedIds);
        _dataService.Save();
    }

    // ── Tema CRUD ────────────────────────────────────────────
    [RelayCommand]
    private void ShowAddTema()
    {
        NewTemaTitle = string.Empty;
        IsAddingTema = true;
    }

    [RelayCommand]
    private void AddTema()
    {
        var title = NewTemaTitle.Trim();
        if (string.IsNullOrEmpty(title))
        {
            IsAddingTema = false;
            return;
        }

        _dataService.AddTema(RoomId, title);
        NewTemaTitle = string.Empty;
        IsAddingTema = false;
        RefreshCards();
    }

    [RelayCommand]
    private void CancelAddTema()
    {
        NewTemaTitle = string.Empty;
        IsAddingTema = false;
    }

    public void RenameTema(string temaId, string newTitle)
    {
        if (string.IsNullOrWhiteSpace(newTitle))
            return;

        _dataService.UpdateTema(RoomId, temaId, title: newTitle.Trim());
        RefreshCards();
    }

    public async Task DeleteTema(string temaId)
    {
        if (ConfirmAction != null && !await ConfirmAction("delete this tema? cards will be unassigned."))
            return;

        _dataService.DeleteTema(RoomId, temaId);
        RefreshCards();
    }

    public void ReorderTemas(List<string> orderedIds)
    {
        _dataService.ReorderTemas(RoomId, orderedIds);
        RefreshCards();
    }

    public void AssignCardToTema(string cardId, string? temaId)
    {
        if (temaId == null)
            _dataService.UpdateCard(cardId, clearTemaId: true);
        else
            _dataService.UpdateCard(cardId, temaId: temaId);

        RefreshCards();
    }

    public void UpdateCardTemaId(string cardId, string? temaId)
    {
        if (temaId == null)
            _dataService.UpdateCard(cardId, clearTemaId: true);
        else
            _dataService.UpdateCard(cardId, temaId: temaId);

        _dataService.Save();
    }

    public void MoveCardToPosition(string cardId, string? targetTemaId, int insertIndex)
    {
        // update tema assignment
        if (targetTemaId == null)
            _dataService.UpdateCard(cardId, clearTemaId: true);
        else
            _dataService.UpdateCard(cardId, temaId: targetTemaId);

        // build target sections card order with the moved card at insertIndex
        var allCards = _dataService.GetCardsForRoom(RoomId);
        var targetSectionCards = allCards
            .Where(c => targetTemaId == null ? c.TemaId == null : c.TemaId == targetTemaId)
            .Where(c => c.Id != cardId)
            .OrderBy(c => c.Order)
            .Select(c => c.Id)
            .ToList();

        insertIndex = Math.Clamp(insertIndex, 0, targetSectionCards.Count);
        targetSectionCards.Insert(insertIndex, cardId);

        // build full room order
        var temas = _dataService.GetTemasForRoom(RoomId);
        var fullOrder = new List<string>();

        // unassigned section
        if (targetTemaId == null)
            fullOrder.AddRange(targetSectionCards);
        else
            fullOrder.AddRange(allCards.Where(c => c.TemaId == null && c.Id != cardId)
                .OrderBy(c => c.Order).Select(c => c.Id));

        // each tema section in order
        foreach (var tema in temas)
        {
            if (tema.Id == targetTemaId)
                fullOrder.AddRange(targetSectionCards);
            else
                fullOrder.AddRange(allCards.Where(c => c.TemaId == tema.Id && c.Id != cardId)
                    .OrderBy(c => c.Order).Select(c => c.Id));
        }

        _dataService.ReorderCards(RoomId, fullOrder);
        _dataService.Save();
        RefreshCards();
    }

    // ── Notes ─────────────────────────────────────────────────
    public void DeselectAllNotes(string? exceptCardId = null, string? exceptNoteId = null)
    {
        foreach (var card in Cards)
        {
            if (card.Id == exceptCardId)
                card.DeselectAllNotes(exceptNoteId);
            else
                card.DeselectAllNotes();
        }
    }

    public void CancelAllNoteAdding()
    {
        foreach (var card in Cards)
        {
            if (card.IsAddingNote)
            {
                card.NewNoteText = string.Empty;
                card.IsAddingNote = false;
            }
        }
    }

    public void RefreshCardTypes()
    {
        _availableCardTypes = new List<CardType>(_dataService.Settings.CardTypes);
        OnPropertyChanged(nameof(AvailableCardTypes));
        OnPropertyChanged(nameof(SelectedCardType));
    }


    // ── Stats ─────────────────────────────────────────────────
    public int TotalCards => _dataService.TotalCards;
    public int ActiveCards => _dataService.ActiveCards;
    public int DoneCards => _dataService.DoneCards;
}

public class TemaOption
{
    public string? TemaId { get; }
    public string Title { get; }

    public TemaOption(string? temaId, string title)
    {
        TemaId = temaId;
        Title = title;
    }
}