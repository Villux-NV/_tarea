using System;

namespace tarea.Models;
public class Tema
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = string.Empty;
    public int Order { get; set; }
    public string RoomId { get; set; } = string.Empty;

    public Tema() { }

    public Tema(string title, string roomId, int order)
    {
        Title = title;
        RoomId = roomId;
        Order = order;
    }
}
