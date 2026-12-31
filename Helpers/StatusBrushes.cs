using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using Tarea.Models;

namespace Tarea.Helpers;

public static class StatusBrushes
{
    // Custom statuses use their own color; built-ins follow the theme
    public static IBrush For(string statusId, IEnumerable<CustomStatus> customStatuses)
    {
        var custom = customStatuses.FirstOrDefault(s => s.Id == statusId);
        if (custom != null && Color.TryParse(custom.ColorHex, out var color))
            return new SolidColorBrush(color);

        var key = statusId switch
        {
            "wip" => "StatusWipBrush",
            "done" => "StatusDoneBrush",
            _ => "StatusTodoBrush"
        };

        return Application.Current!.Resources.TryGetResource(key, null, out var res) && res is IBrush brush
            ? brush
            : Brushes.Gray;
    }
}
