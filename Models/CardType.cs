using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Tarea.Models;

public class CardType
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = string.Empty;
    public bool IsBuiltIn { get; set; }
    public bool ShowStatus { get; set; } = true;
    public bool ShowUrgency { get; set; } = true;
    public bool ShowDueDate { get; set; } = true;
    public bool ShowTitle { get; set; } = true;
    public bool IsStatusStatic { get; set; } = false;
    public string? StaticStatusId { get; set; } = null;


    public static CardType CreateTask() => new()
    {
        Id = "task",
        Name = "task",
        IsBuiltIn = true,
        ShowStatus = true,
        ShowUrgency = true,
        ShowDueDate = true,
        ShowTitle = true,
        IsStatusStatic = false,
    };

    public static CardType CreateNote() => new()
    {
        Id = "note",
        Name = "note",
        IsBuiltIn = true,
        ShowStatus = false,
        ShowUrgency = false,
        ShowDueDate = false,
        ShowTitle = false,
        IsStatusStatic = false,
    };

    public static List<CardType> CreateDefaults() => new()
    {
        CreateTask(),
        CreateNote()
    };

}
