using System;

namespace Tarea.Models;

public class CustomStatus
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Label { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#E8B4B8";  // default rose
}
