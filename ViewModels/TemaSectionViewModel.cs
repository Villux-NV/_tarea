using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using tarea.Models;
using Tarea.ViewModels;

namespace Tarea.ViewModels;

public partial class TemaSectionViewModel : ObservableObject
{
    [ObservableProperty]
    private string? _temaId;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private int _order;

    [ObservableProperty]
    private bool _isDragOver;

    [ObservableProperty]
    private bool _isEditingTitle;

    [ObservableProperty]
    private string _editTitleText = string.Empty;

    [ObservableProperty]
    private ObservableCollection<CardViewModel> _cards = new();

    public bool IsUnassigned => TemaId == null;

    [ObservableProperty]
    private bool _hasTemas;

    public int CardCount => Cards.Count;

    public TemaSectionViewModel(Tema? tema, bool hasTemas)
    {
        if (tema != null)
        {
            TemaId = tema.Id;
            Title = tema.Title;
            Order = tema.Order;
        }
        else
        {
            // unassigned sections - always first
            Title = "unassigned";
            Order = -1;
        }

        HasTemas = hasTemas;
    }

    public void RefreshCardCount()
    {
        OnPropertyChanged(nameof(CardCount));
    }
}
