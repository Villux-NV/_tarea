using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Collections.Generic;
using System.Linq;
using Tarea.Helpers;
using Tarea.Models;
using Tarea.Services;
using Tarea.ViewModels;

namespace Tarea.Views;

public partial class RoomView : UserControl
{
    private DispatcherTimer? _longPressTimer;
    private CardNoteViewModel? _longPressTarget;
    private bool _cardDragInitiated;
    private bool _longPressFired;
    private bool _isNoteDragging;

    // card drag tracking
    private Point _cardDragStartPoint;
    private bool _isCardDragStarting;
    private CardViewModel? _cardBeingDragged;
    private PointerPressedEventArgs? _cardDragPressEvent;
    private const double CardDragThreshold = 8;
    private TemaSectionViewModel? _highlightedSection;

    // live card reorder tracking
    private CardViewModel? _draggedCardVm;
    private TemaSectionViewModel? _dragOriginalSection;
    private int _dragOriginalIndex = -1;
    private TemaSectionViewModel? _dragCurrentSection;
    private DateTime _lastCardReorderTime = DateTime.MinValue;
    private const int CardReorderCooldownMs = 250;

    // hold to drag: track start position and movement threshold
    private Point _longPressStartPos;
    private PointerPressedEventArgs? _longPressEvent;
    private const double NoteDragThreshold = 8;

    private readonly DataService _dataService;
    private bool _navRailInitialized;

    public RoomView() : this(null!) { }

    public RoomView(DataService dataService)
    {
        _dataService = dataService;
        InitializeComponent();

        KeyDown += RoomView_KeyDown;

        // Tunneling handler for click-outside-to-deselect
        AddHandler(PointerPressedEvent, RoomGrid_PointerPressed,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);

        // Watch for stat changes to update ratio bar
        DataContextChanged += (s, e) =>
        {
            _navRailInitialized = false;
            if (DataContext is RoomViewModel vm)
            {
                vm.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName is nameof(vm.TodoCardCount)
                        or nameof(vm.WipCardCount)
                        or nameof(vm.DoneCardCount))
                    {
                        UpdateRatioBar(vm);
                    }
                    // rebuild nav rail markers when sections change
                    if (args.PropertyName is nameof(vm.HasTemas) or nameof(vm.Sections))
                    {
                        Dispatcher.UIThread.Post(UpdateNavRailMarkers, DispatcherPriority.Loaded);
                    }
                };
                UpdateRatioBar(vm);

                // deferred nav rail init after layout
                Dispatcher.UIThread.Post(() =>
                {
                    InitNavRail();
                }, DispatcherPriority.Loaded);
            }
        };

        // don't leave the add boxes open for the next visit
        DetachedFromVisualTree += (s, e) =>
        {
            AddCardPanel.IsVisible = false;
            CboCardType.IsVisible = false;
            BtnToggleAddCard.IsVisible = true;
            (DataContext as RoomViewModel)?.CancelAddTemaCommand.Execute(null);
        };

        AddHandler(DragDrop.DropEvent, OnNoteDrop);
        AddHandler(DragDrop.DragOverEvent, OnNoteDragOver);
    }



    // ── Nav Rail ─────────────────────────────────────
    private void InitNavRail()
    {
        if (_navRailInitialized)
            return;

        _navRailInitialized = true;

        MainScrollViewer.ScrollChanged += (s, e) =>
        {
            UpdateNavRailScrollPosition();
        };

        // also update when layout changes
        MainScrollViewer.PropertyChanged += (s, e) =>
        {
            if (e.Property.Name == "Extent" || e.Property.Name == "Viewport")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateNavRailScrollPosition();
                    UpdateNavRailMarkers();
                }, DispatcherPriority.Loaded);
            }
        };

        UpdateNavRailScrollPosition();
        UpdateNavRailMarkers();
    }

    private void UpdateNavRailScrollPosition()
    {
        var extent = MainScrollViewer.Extent.Height;
        var viewport = MainScrollViewer.Viewport.Height;
        var offset = MainScrollViewer.Offset.Y;

        if (extent <= viewport)
        {
            NavRailPositionText.Text = "0";
            return;
        }

        var maxScroll = extent - viewport;
        var percent = (int)Math.Round(offset / maxScroll * 100);
        percent = Math.Clamp(percent, 0, 100);
        NavRailPositionText.Text = percent.ToString();
    }

    private void UpdateNavRailMarkers()
    {
        NavRailCanvas.Children.Clear();

        if (DataContext is not RoomViewModel vm || !vm.HasTemas)
            return;

        var trackHeight = NavRailCanvas.Bounds.Height;
        if (trackHeight <= 0)
            return;

        // the unassigned section is always first and gets its own marker
        var sections = vm.Sections.ToList();
        if (sections.Count < 2)
            return;

        var mode = _dataService.Settings.NavRailMarkerMode;
        var muted = GetBrushColor("MutedBrush");
        var rose = GetBrushColor("RoseBrush");

        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            double yPos;

            if (mode == NavRailMarkerMode.EvenlySpaced)
            {
                // distribute markers evently along the track
                yPos = (double)i / (sections.Count - 1) * trackHeight;
            }
            else // proportional
            {
                yPos = GetSectionScrollFraction(section) * trackHeight;
            }

            // clamp to track bounds
            yPos = Math.Clamp(yPos, 6, Math.Max(6, trackHeight - 6));

            // marker: small dash with abbreviated title
            var marker = new Border
            {
                Width = 24,
                Height = 12,
                Background = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand),
                Tag = section.TemaId,
                Child = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Children =
                    {
                        new Border
                        {
                            Width = 8,
                            Height = 1,
                            Background = new SolidColorBrush(rose),
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                            Margin = new Thickness(0, 0, 2, 0)
                        },
                        new TextBlock
                        {
                            Text = section.IsUnassigned ? "○"
                                : section.Title.Length > 2
                                    ? section.Title[..2].ToLowerInvariant()
                                    : section.Title.ToLowerInvariant(),
                            FontSize = section.IsUnassigned ? 9 : 7,
                            Foreground = new SolidColorBrush(muted),
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        }
                    }
                }
            };

            // position on canvas
            Canvas.SetLeft(marker, 2);
            Canvas.SetTop(marker, yPos - 6);

            marker.PointerPressed += NavRailMarker_Click;

            NavRailCanvas.Children.Add(marker);
        }

    }

    private double GetSectionScrollFraction(TemaSectionViewModel section)
    {
        var extent = MainScrollViewer.Extent.Height;
        if (extent <= 0)
            return 0;

        var sectionOffset = FindSectionOffset(section);
        return sectionOffset / extent;
    }

    private double FindSectionOffset(TemaSectionViewModel section)
    {
        foreach (var child in SectionItemsControl.GetVisualChildren())
        {
            var offset = FindSectionOffsetRecursive(child, section);
            if (offset >= 0)
                return offset;
        }
        return 0;
    }

    private double FindSectionOffsetRecursive(Visual parent, TemaSectionViewModel section)
    {
        if (parent is Control c && c.DataContext == section)
        {
            try
            {
                var point = c.TranslatePoint(new Point(0, 0), SectionItemsControl);
                return point?.Y ?? 0;
            }
            catch
            {
                return 0;
            }
        }

        foreach (var child in parent.GetVisualChildren())
        {
            if (child is Control ctrl && ctrl.DataContext is TemaSectionViewModel)
            {
                var result = FindSectionOffsetRecursive(child, section);
                if (result >= 0)
                    return result;
            }
            else if (child is not Border || (child is Border b && b.Tag as string != "CardRoot"))
            {
                var result = FindSectionOffsetRecursive(child, section);
                if (result >= 0)
                    return result;
            }
        }

        return -1;
    }

    private void NavRailMarker_Click(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border marker)
            return;

        if (DataContext is not RoomViewModel vm)
            return;

        var temaId = marker.Tag as string;  // null = unassigned

        var section = vm.Sections.FirstOrDefault(s => s.TemaId == temaId);
        if (section == null)
            return;

        var offset = FindSectionOffset(section);
        MainScrollViewer.Offset = new Vector(0, offset);

        e.Handled = true;
    }
    
    // ── Card Events ─────────────────────────────────────
    private void Card_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _cardDragInitiated = false;
        var source = e.Source as Visual;

        if (ViewHelpers.IsInsideTaggedArea(source, "NoteRow", "NoteAddArea", "NoteDropZone"))
            return;

        if (ViewHelpers.IsInsideTaggedArea(source, "CardDragHandle"))
        {
            _cardDragInitiated = true;
        }
    }

    private void Card_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_cardDragInitiated) 
            return;

    }

    // ── Card Drag ──────────────────────────────────────
    private void CardDragHandle_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control control && control.DataContext is CardViewModel card)
        {
            var props = e.GetCurrentPoint(this).Properties;
            if (props.IsLeftButtonPressed)
            {
                _cardDragStartPoint = e.GetPosition(this);
                _isCardDragStarting = true;
                _cardBeingDragged = card;
                _cardDragPressEvent = e;
                e.Handled = true;
            }
        }
    }

    private async void CardDragHandle_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isCardDragStarting || _cardBeingDragged == null || _cardDragPressEvent == null)
            return;

        var currentPos = e.GetPosition(this);
        var delta = currentPos - _cardDragStartPoint;

        if (Math.Abs(delta.X) < CardDragThreshold && Math.Abs(delta.Y) < CardDragThreshold)
            return;

        _isCardDragStarting = false;
        var pressEvent = _cardDragPressEvent;

        // live reorder tracking
        _draggedCardVm = _cardBeingDragged;
        _dragOriginalSection = FindSectionContainingCard(_draggedCardVm);
        _dragOriginalIndex = _dragOriginalSection?.Cards.IndexOf(_draggedCardVm) ?? -1;
        _dragCurrentSection = _dragOriginalSection;
        _draggedCardVm.DragOpacity = 0.15;

        var item = new DataTransferItem();
        item.Set(DataFormat.Text, "CardDrag:" + _cardBeingDragged.Id);
        var dragData = new DataTransfer();
        dragData.Add(item);

        try
        {
            var result = await DragDrop.DoDragDropAsync(pressEvent, dragData, DragDropEffects.Move);

            if (result == DragDropEffects.Move)
                PersistCardDragResult();
            else
                RevertCardDrag();
        }
        finally
        {
            if (_draggedCardVm != null)
                _draggedCardVm.DragOpacity = 1.0;

            _cardBeingDragged = null;
            _cardDragPressEvent = null;
            _draggedCardVm = null;
            _dragOriginalSection = null;
            _dragOriginalIndex = -1;
            _dragCurrentSection = null;
            ClearTemaDragHighlight();
        }
    }

    private void CardDragHandle_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _isCardDragStarting = false;
        _cardBeingDragged = null;
    }

    private void UpdateTemaDragHightlight(TemaSectionViewModel? section)
    {
        if (_highlightedSection != null && _highlightedSection != section)
            _highlightedSection.IsDragOver = false;

        if (section != null)
            section.IsDragOver = true;

        _highlightedSection = section;
    }

    private void ClearTemaDragHighlight()
    {
        if (_highlightedSection != null)
        {
            _highlightedSection.IsDragOver = false;
            _highlightedSection = null;
        }
    }

    // ── Card Flip ──────────────────────────────────────
    private void FlipCard_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button btn) 
            return;

        var (front, back) = ViewHelpers.FindCardFaces(btn);
        if (front == null || back == null) 
            return;

        var isShowingFront = (btn.Tag as string) == "front";
        AnimateFlip(isShowingFront ? front : back, isShowingFront ? back : front);
    }

    private void AnimateFlip(Border hiding, Border showing)
    {
        var hideTransform = new ScaleTransform(1, 1);
        hiding.RenderTransform = hideTransform;
        hiding.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        var showTransform = new ScaleTransform(0, 1);
        showing.RenderTransform = showTransform;
        showing.RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative);

        AnimateScaleX(hideTransform, 1, 0, 150, () =>
        {
            AnimateScaleX(showTransform, 0, 1, 150);
        });
    }

    private static void AnimateScaleX(ScaleTransform transform, double from, double to, int durationMs,
        Action? onComplete = null)
    {
        int steps = Math.Max(1, durationMs / 16);
        int currentStep = 0;
        transform.ScaleX = from;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (s, e) =>
        {
            currentStep++;
            if (currentStep >= steps)
            {
                timer.Stop();
                transform.ScaleX = to;
                onComplete?.Invoke();
            }
            else
            {
                double t = (double)currentStep / steps;
                double eased = t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
                transform.ScaleX = from + (to - from) * eased;
            }
        };
        timer.Start();
    }


    // ── Manual hide ─────────────────────────────────────
    private void HideCard_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not CardViewModel cardVm)
            return;

        var (front, back) = ViewHelpers.FindCardFaces(btn);

        AnimateCardHide(cardVm, () =>
        {
            // turn it back to the front, so that's what shows if it's unhidden
            if (front != null) front.RenderTransform = new ScaleTransform(1, 1);
            if (back != null) back.RenderTransform = new ScaleTransform(0, 1);
        });
    }


    // ── Status Badge Click ──────────────────────────────
    private void StatusBadge_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.DataContext is not CardViewModel cardVm)
            return;

        if (cardVm.Status != CardStatus.Done) 
            return;

        if (_dataService.Settings.HideOnComplete) 
            return;

        // Pulse the card border green → rose
        var cardBorder = FindCardBorder(btn);
        if (cardBorder != null)
            PulseDoneCard(cardBorder);
    }


    // ── Completed Icons ─────────────────────────────────
    private void CompletedIcon_Click(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control el && el.DataContext is CardViewModel cardVm)
        {
            if (cardVm.IsHidden)
            {
                cardVm.IsHidden = false;
                if (DataContext is RoomViewModel vm)
                {
                    var currentIndex = vm.Cards.IndexOf(cardVm);
                    if (currentIndex > 0)
                        vm.Cards.Move(currentIndex, 0);
                }
            }
            else
            {
                cardVm.IsHidden = true;
            }
        }
        e.Handled = true;
    }


    // ── Marquee Title Scroll ─────────────────────────────
    private DispatcherTimer? _marqueeTimer;

    private void CardTitle_PointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is not Border border) 
            return;

        var tb = ViewHelpers.FindVisualChild<TextBlock>(border);
        if (tb == null) 
            return;

        tb.TextTrimming = TextTrimming.None;
        tb.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var desiredWidth = tb.DesiredSize.Width;
        var availableWidth = border.Bounds.Width;

        if (desiredWidth <= availableWidth)
        {
            tb.TextTrimming = TextTrimming.CharacterEllipsis;
            return;
        }

        var overflow = desiredWidth - availableWidth + 20;
        tb.Width = desiredWidth;

        var tt = new TranslateTransform(0, 0);
        tb.RenderTransform = tt;

        double totalDuration = overflow * 30;
        double elapsed = 0;
        bool reversing = false;
        double startDelay = 400;

        _marqueeTimer?.Stop();
        _marqueeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _marqueeTimer.Tick += (s, ev) =>
        {
            if (startDelay > 0) { startDelay -= 16; return; }
            elapsed += 16;
            double progress = Math.Min(elapsed / totalDuration, 1.0);
            double eased = 0.5 * (1 - Math.Cos(progress * Math.PI));

            if (!reversing)
            {
                tt.X = -overflow * eased;
                if (progress >= 1.0) { elapsed = 0; reversing = true; }
            }
            else
            {
                tt.X = -overflow * (1 - eased);
                if (progress >= 1.0) { elapsed = 0; reversing = false; startDelay = 300; }
            }
        };
        _marqueeTimer.Start();
    }

    private void CardTitle_PointerExited(object? sender, PointerEventArgs e)
    {
        _marqueeTimer?.Stop();
        _marqueeTimer = null;
        if (sender is not Border border) return;
        var tb = ViewHelpers.FindVisualChild<TextBlock>(border);
        if (tb == null) return;
        tb.TextTrimming = TextTrimming.CharacterEllipsis;
        tb.Width = double.NaN;
        tb.RenderTransform = new TranslateTransform(0, 0);
    }


    // ── Notes: select, edit, long-press crossout ────────
    private void Note_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (sender is not Control el || el.DataContext is not CardNoteViewModel noteVm)
            return;

        var source = e.Source as Visual;

        // Don't interfere with drag handle or delete button
        if (source is Control c && (c.Cursor?.ToString() == "SizeAll" || c is Button))
            return;
        if (ViewHelpers.IsInsideTaggedArea(source, "NoteDragHandle"))
            return;

        if (e.ClickCount == 2)
        {
            Note_DoubleClick(el, noteVm);
            e.Handled = true;
            return;
        }

        _longPressFired = false;
        _longPressTarget = noteVm;
        _isNoteDragging = false;
        _longPressStartPos = e.GetPosition(this);
        _longPressEvent = e;

        var holdMs = _dataService.Settings.HoldToCrossOutMs;

        _longPressTimer?.Stop();
        _longPressTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(holdMs)
        };
        _longPressTimer.Tick += (s, args) =>
        {
            _longPressTimer?.Stop();
            _longPressFired = true;
            _longPressTarget?.ToggleCrossedOut();
            _longPressTarget = null;
            _longPressEvent = null;
        };
        _longPressTimer.Start();

        if (sender is Control senderControl)
            e.Pointer.Capture(senderControl);

        e.Handled = true;
    }

    private void Note_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        e.Pointer.Capture(null);

        _longPressTimer?.Stop();
        _longPressTimer = null;
        _longPressEvent = null;

        if (_isNoteDragging)
        {
            _isNoteDragging = false;
            _longPressTarget = null;
            return;
        }

        if (_longPressFired)
        {
            _longPressTarget = null;
            return;
        }

        // Single click → toggle selection
        if (_longPressTarget != null && sender is Control el)
        {
            var noteVm = _longPressTarget;
            _longPressTarget = null;

            if (DataContext is RoomViewModel roomVm)
            {
                if (noteVm.IsSelected)
                {
                    noteVm.Deselect();
                }
                else
                {
                    var cardVm = FindCardViewModel(el);
                    roomVm.DeselectAllNotes(cardVm?.Id, noteVm.Id);
                    noteVm.Select();
                }
            }
        }
    }

    private async void Note_PointerMoved(object? sender, PointerEventArgs e)
    {
        // only act while a long-press is pending (not yet fired, not already draggin)
        if (_longPressTarget == null || _longPressFired || _isNoteDragging)
            return;

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        var currentPos = e.GetPosition(this);
        var delta = currentPos - _longPressStartPos;

        if (Math.Abs(delta.X) > NoteDragThreshold || Math.Abs(delta.Y) > NoteDragThreshold)
        {
            // movement detected > cancel cross-out timer and start drag
            _longPressTimer?.Stop();
            _longPressTimer = null;
            _isNoteDragging = true;

            var noteVm = _longPressTarget;
            var pressEvent = _longPressEvent;
            _longPressTarget = null;
            _longPressEvent = null;

            if (pressEvent == null)
                return;

            e.Pointer.Capture(null);

            var item = new DataTransferItem();
            item.Set(DataFormat.Text, "TareaNote:" + noteVm.Id + "|" + noteVm.CardId);
            var data = new DataTransfer();
            data.Add(item);

            await DragDrop.DoDragDropAsync(pressEvent, data, DragDropEffects.Move);

            _isNoteDragging = false;
        }
    }

    private void Note_DoubleClick(Control el, CardNoteViewModel noteVm)
    {
        _longPressTimer?.Stop();
        _longPressTimer = null;
        _longPressTarget = null;

        if (DataContext is RoomViewModel roomVm)
        {
            var cardVm = FindCardViewModel(el);
            roomVm.DeselectAllNotes(cardVm?.Id, noteVm.Id);
        }
        noteVm.StartEdit();
    }

    private async void NoteDragHandle_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control handle || handle.DataContext is not CardNoteViewModel noteVm)
            return;

        _longPressTimer?.Stop();
        _longPressTimer = null;
        _isNoteDragging = true;

        var item = new DataTransferItem();
        item.Set(DataFormat.Text, "TareaNote:" + noteVm.Id + "|" + noteVm.CardId);
        var data = new DataTransfer();
        data.Add(item);

        await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Move);

        _isNoteDragging = false;
        e.Handled = true;
    }

    private void AddNoteButton_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Control c && c.DataContext is CardViewModel cardVm)
        {
            cardVm.ShowAddNoteCommand.Execute(null);

            // Walk up to find the card root, then search down for the note add textbox
            var current = c as Visual;
            Visual? cardRoot = null;
            while (current != null)
            {
                if (current is Border b && (b.Tag as string) == "CardRoot")
                { cardRoot = current; break; }
                current = current.GetVisualParent();
            }

            if (cardRoot != null)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    // auto scroll the notes area to the bottom so the input is visible
                    var noteZone = FindTaggedDescendant(cardRoot, "NoteDropZone");
                    if (noteZone != null)
                    {
                        var sv = ViewHelpers.FindVisualChild<ScrollViewer>(noteZone);
                        sv?.ScrollToEnd();
                    }

                    var tb = FindNoteAddTextBox(cardRoot);
                    tb?.Focus();
                }, DispatcherPriority.Loaded);
            }
        }
    }

    private TextBox? FindNoteAddTextBox(Visual parent)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (child is Border b && (b.Tag as string) == "NoteAddArea")
            {
                var tb = ViewHelpers.FindVisualChild<TextBox>(b);
                if (tb != null) return tb;
            }

            var result = FindNoteAddTextBox(child);
            if (result != null) return result;
        }
        return null;
    }


    // ── Note Drag-Drop ──────────────────────────────────
    private void ClearAllDropIndicators()
    {
        if (DataContext is not RoomViewModel roomVm) 
            return;

        foreach (var card in roomVm.Cards)
        {
            card.IsDropIndicatorAtEnd = false;
            foreach (var note in card.Notes)
                note.IsDropIndicatorAbove = false;
        }
    }

    private void OnNoteDragOver(object? sender, DragEventArgs e)
    {
        var text = e.DataTransfer.TryGetText();

        // card drag
        if (text != null && text.StartsWith("CardDrag:"))
        {
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;

            var targetSection = FindTemaSectionUnderPoint(e);
            UpdateTemaDragHightlight(targetSection);

            if (targetSection == null || _draggedCardVm == null)
                return;

            // cooldown to prevent flicker
            if ((DateTime.UtcNow - _lastCardReorderTime).TotalMilliseconds < CardReorderCooldownMs)
                return;

            // find target card under pointer
            var cardSource = e.Source as Visual;
            CardViewModel? cardTarget = null;
            var cardCurrent = cardSource;

            while (cardCurrent != null)
            {
                if (cardCurrent is Border b && (b.Tag as string) == "CardRoot" 
                    && b.DataContext is CardViewModel cvm)
                {
                    cardTarget = cvm;
                    break;
                }
                cardCurrent = cardCurrent.GetVisualParent();
            }

            if (cardTarget == _draggedCardVm)
                return;

            if (cardTarget != null)
            {
                var targetIdx = targetSection.Cards.IndexOf(cardTarget);
                if (targetIdx < 0)
                    return;

                if (targetSection == _dragCurrentSection)
                {
                    // same section - move within stack
                    var currentIdx = _dragCurrentSection.Cards.IndexOf(_draggedCardVm);
                    if (currentIdx >= 0 && currentIdx != targetIdx)
                    {
                        _dragCurrentSection.Cards.Move(currentIdx, targetIdx);
                        _lastCardReorderTime = DateTime.UtcNow;
                    }
                }
                else
                {
                    // cross-section - move between salas
                    _dragCurrentSection?.Cards.Remove(_draggedCardVm);
                    targetSection.Cards.Insert(targetIdx, _draggedCardVm);
                    _dragCurrentSection = targetSection;
                    _lastCardReorderTime = DateTime.UtcNow;
                }
            }
            else if (targetSection != _dragCurrentSection)
            {
                // hovering over section background
                _dragCurrentSection?.Cards.Remove(_draggedCardVm);
                targetSection.Cards.Add(_draggedCardVm);
                _dragCurrentSection = targetSection;
                _lastCardReorderTime = DateTime.UtcNow;
            }

            return;
        }

        // note drag
        if (text == null || !text.StartsWith("TareaNote:"))
            return;

        e.DragEffects = DragDropEffects.Move;
        e.Handled = true;

        ClearAllDropIndicators();

        var source = e.Source as Visual;
        CardNoteViewModel? targetNote = null;
        CardViewModel? targetCard = null;

        var current = source;
        while (current != null)
        {
            if (current is Control c)
            {
                if (targetNote == null && c.DataContext is CardNoteViewModel noteVm
                    && c is Border b && (b.Tag as string) == "NoteRow")
                {
                    targetNote = noteVm;

                    // Determine if pointer is in the top or bottom half of the note row
                    var pos = e.GetPosition(b);
                    bool inTopHalf = pos.Y < b.Bounds.Height / 2;

                    if (inTopHalf)
                    {
                        noteVm.IsDropIndicatorAbove = true;
                    }
                    else
                    {
                        // "Below this note" = "above the next note", or "at end"
                        var cardVm = FindCardViewModelFromVisual(current);
                        if (cardVm != null)
                        {
                            int idx = -1;
                            for (int i = 0; i < cardVm.Notes.Count; i++)
                            {
                                if (cardVm.Notes[i].Id == noteVm.Id) { idx = i; break; }
                            }
                            if (idx >= 0 && idx < cardVm.Notes.Count - 1)
                                cardVm.Notes[idx + 1].IsDropIndicatorAbove = true;
                            else
                                cardVm.IsDropIndicatorAtEnd = true;
                        }
                    }
                }
                if (targetCard == null && c.DataContext is CardViewModel cvm)
                    targetCard = cvm;
            }
            if (targetCard != null && targetNote != null) break;
            current = current.GetVisualParent();
        }

        // If we're over the card's note zone but not on a specific note → show at end
        if (targetNote == null && targetCard != null)
        {
            targetCard.IsDropIndicatorAtEnd = true;
        }
    }

    private void OnNoteDrop(object? sender, DragEventArgs e)
    {
        ClearAllDropIndicators();

        var text = e.DataTransfer.TryGetText();

        // card drag
        if (text != null && text.StartsWith("CardDrag:"))
        {
            ClearTemaDragHighlight();
            e.DragEffects = DragDropEffects.Move;
            e.Handled = true;
            return;
        }

        // note drag
        if (text == null || !text.StartsWith("TareaNote:"))
            return;

        var payload = text.Substring("TareaNote:".Length);
        var parts = payload.Split('|');
        if (parts.Length != 2) return;

        var draggedNoteId = parts[0];
        var draggedFromCardId = parts[1];

        if (DataContext is not RoomViewModel roomVm) return;

        var sourceCard = roomVm.Cards.FirstOrDefault(c => c.Id == draggedFromCardId);
        var draggedNote = sourceCard?.Notes.FirstOrDefault(n => n.Id == draggedNoteId);
        if (sourceCard == null || draggedNote == null) return;

        var source = e.Source as Visual;
        CardNoteViewModel? targetNote = null;
        CardViewModel? targetCard = null;
        bool inTopHalf = true;

        var current = source;
        while (current != null)
        {
            if (current is Control c)
            {
                if (targetNote == null && c.DataContext is CardNoteViewModel noteVm
                    && c is Border b && (b.Tag as string) == "NoteRow")
                {
                    targetNote = noteVm;
                    var pos = e.GetPosition(b);
                    inTopHalf = pos.Y < b.Bounds.Height / 2;
                }
                if (targetCard == null && c.DataContext is CardViewModel cvm)
                    targetCard = cvm;
            }
            if (targetCard != null && targetNote != null) break;
            current = current.GetVisualParent();
        }

        if (targetCard == null) return;
        if (draggedNote.Id == targetNote?.Id) return;

        if (draggedFromCardId == targetCard.Id)
        {
            // Same card reorder
            if (targetNote != null)
            {
                int fromIndex = -1, toIndex = -1;
                for (int i = 0; i < targetCard.Notes.Count; i++)
                {
                    if (targetCard.Notes[i].Id == draggedNoteId) fromIndex = i;
                    if (targetCard.Notes[i].Id == targetNote.Id) toIndex = i;
                }
                if (fromIndex >= 0 && toIndex >= 0)
                {
                    // Adjust for bottom-half drops: insert after the target
                    if (!inTopHalf && toIndex < targetCard.Notes.Count - 1)
                        toIndex = fromIndex < toIndex ? toIndex : toIndex + 1;
                    targetCard.ReorderNote(fromIndex, toIndex);
                }
            }
            // If no target note, dropping in empty space does nothing for same-card
        }
        else
        {
            // Cross-card move
            if (targetNote != null)
            {
                int toIndex = 0;
                for (int i = 0; i < targetCard.Notes.Count; i++)
                {
                    if (targetCard.Notes[i].Id == targetNote.Id) { toIndex = i; break; }
                }
                if (!inTopHalf) toIndex++;
                targetCard.AcceptNoteFromOutside(draggedNote, toIndex);
            }
            else
            {
                targetCard.AcceptNoteAtEnd(draggedNote);
            }
        }

        e.Handled = true;
    }


    // ── Note Editing ─────────────────────────────────────
    private void NoteEdit_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not CardNoteViewModel noteVm) return;
        if (e.Key == Key.Enter) { noteVm.CommitEditCommand.Execute(null); e.Handled = true; }
        else if (e.Key == Key.Escape) { noteVm.CancelEditCommand.Execute(null); e.Handled = true; }
    }

    private void NoteAdd_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not CardViewModel cardVm) return;
        if (e.Key == Key.Enter) { cardVm.AddNoteCommand.Execute(null); e.Handled = true; }
        else if (e.Key == Key.Escape) { cardVm.CancelAddNoteCommand.Execute(null); e.Handled = true; }
    }

    private void EditTitle_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Control c && c.DataContext is CardViewModel cardVm)
        {
            cardVm.StartTitleEdit();
        }
    }

    private void BackTitleEdit_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not CardViewModel cardVm)
            return;

        if (e.Key == Key.Enter)
        {
            cardVm.CommitTitleEditCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            cardVm.CancelTitleEditCommand.Execute(null);
            e.Handled = true;
        }
    }


    // ── Add Card ─────────────────────────────────────────
    private void AddCard_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is RoomViewModel vm)
        {
            vm.AddCardCommand.Execute(null);
            // Keep panel open for rapid entry
            Dispatcher.UIThread.Post(() =>
            {
                TxtAddCard.Focus();
            }, DispatcherPriority.Loaded);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            AddCardPanel.IsVisible = false;
            CboCardType.IsVisible = false;
            BtnToggleAddCard.IsVisible = true;
            e.Handled = true;
        }
    }

    // ── Tema Section Events ──────────────────────────────
    private void TemaTitle_Click(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control c && c.DataContext is TemaSectionViewModel section)
        {
            section.EditTitleText = section.Title;
            section.IsEditingTitle = true;
            e.Handled = true;
        }
    }

    private void TemaEdit_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control c || c.DataContext is not TemaSectionViewModel section)
            return;

        if (e.Key == Key.Enter)
        {
            if (DataContext is RoomViewModel vm && !string.IsNullOrWhiteSpace(section.EditTitleText))
            {
                vm.RenameTema(section.TemaId!, section.EditTitleText.Trim());
            }

            section.IsEditingTitle = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            section.IsEditingTitle = false;
            e.Handled = true;
        }
    }

    private void TemaEdit_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox tb && tb.DataContext is TemaSectionViewModel section)
        {
            if (section.IsEditingTitle)
            {
                var trimmed = section.EditTitleText?.Trim();
                if (!string.IsNullOrEmpty(trimmed) && DataContext is RoomViewModel vm)
                {
                    vm.RenameTema(section.TemaId!, trimmed);
                }
                section.IsEditingTitle = false;
            }
        }
    }

    private async void TemaDelete_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is Control c && c.DataContext is TemaSectionViewModel section
            && DataContext is RoomViewModel vm)
        {
            await vm.DeleteTema(section.TemaId!);
        }
    }

    private void TemaOption_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not Control c)
            return;

        var temaOption = c.DataContext;
        if (temaOption == null)
            return;

        var current = c as Visual;
        CardViewModel? cardVm = null;
        while (current != null)
        {
            if (current is Control ctrl && ctrl.DataContext is CardViewModel cvm)
            {
                cardVm = cvm;
                break;
            }
            current = current.GetVisualParent();
        }

        if (cardVm == null)
            return;

        var temaIdProp = temaOption.GetType().GetProperty("TemaId");
        var temaId = temaIdProp?.GetValue(temaOption) as string;

        cardVm.SetTema(temaId);
    }

    // ── Add Tema ──────────────────────────────
    private void ToggleAddTema_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is RoomViewModel vm)
        {
            vm.ShowAddTemaCommand.Execute(null);
            Dispatcher.UIThread.Post(() =>
            {
                TxtAddTema.Focus();
                TxtAddTema.SelectAll();
            }, DispatcherPriority.Loaded);
        }
    }

    private void AddTema_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is RoomViewModel vm)
        {
            vm.AddTemaCommand.Execute(null);
            Dispatcher.UIThread.Post(() =>
            {
                TxtAddTema.Focus();
            }, DispatcherPriority.Loaded);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && DataContext is RoomViewModel vm2)
        {
            vm2.CancelAddTemaCommand.Execute(null);
            e.Handled = true;
        }
    }

    // ── Card Type ──────────────────────────
    private void CardType_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CboCardType.SelectedItem is CardType selected 
            && DataContext is RoomViewModel vm)
        {
            vm.SelectedCardTypeId = selected.Id;
        }
    }

    // ── Focus-on-visible ─────────────────────────────────
    private void InputField_AttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (sender is TextBox tb)
        {
            Dispatcher.UIThread.Post(() =>
            {
                tb.Focus();
                tb.SelectAll();
            }, DispatcherPriority.Loaded);
        }
    }


    // ── Click-outside-to-deselect ────────────────────────
    private void RoomGrid_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        if (DataContext is RoomViewModel vm)
        {
            var source = e.Source as Control;

            bool insideNoteRow = false;
            bool insideNoteAddArea = false;
            bool insideTemaEdit = false;

            var current = source;
            while (current != null)
            {
                if (AddCardPanel.IsVisible)
                {
                    // ComboBox items are hosted in a popup and are not visual
                    // descendants of the ComboBox itself.
                    bool insideAddCard = CboCardType.IsDropDownOpen;
                    var walk = source as Visual;
                    while (!insideAddCard && walk != null)
                    {
                        if (walk == AddCardPanel || walk == BtnToggleAddCard || walk == CboCardType)
                        {
                            insideAddCard = true;
                            break;
                        }
                        walk = walk.GetVisualParent();
                    }

                    if (!insideAddCard)
                    {
                        AddCardPanel.IsVisible = false;
                        CboCardType.IsVisible = false;
                        BtnToggleAddCard.IsVisible = true;
                    }
                }

                if (vm.IsAddingTema)
                {
                    bool insideAddTema = false;
                    var walk = source as Visual;
                    while (walk != null)
                    {
                        if (walk is Control c2 && c2.Name == "TxtAddTema")
                        {
                            insideAddTema = true;
                            break;
                        }

                        if (walk is StackPanel sp && sp.DataContext == vm
                            && walk.GetVisualParent() is Grid g
                            && Grid.GetColumn((Control)walk) == 1)
                        {
                            insideAddTema = true;
                            break;
                        }
                        walk = walk.GetVisualParent();
                    }

                    if (!insideAddTema)
                    {
                        vm.CancelAddTemaCommand.Execute(null);
                    }
                }

                if (current is Border b)
                {
                    var tag = b.Tag as string;
                    if (tag == "NoteRow")
                        insideNoteRow = true;

                    if (tag == "NoteAddArea" && current.DataContext is CardViewModel addCard
                        && addCard.IsAddingNote)
                        insideNoteAddArea = true;
                }

                if (current is Button btn && (btn.Tag as string) == "NoteAddArea")
                    insideNoteAddArea = true;

                if (current is TextBox && current.DataContext is TemaSectionViewModel editSection
                    && editSection.IsEditingTitle)
                    insideTemaEdit = true;

                current = current.Parent as Control;
            }

            if (!insideNoteAddArea)
                vm.CancelAllNoteAdding();
            if (!insideNoteRow)
                vm.DeselectAllNotes();

            // commit tema title edits when clicking outside
            if (!insideTemaEdit)
            {
                foreach (var section in vm.Sections.ToList())
                {
                    if (section.IsEditingTitle)
                    {
                        var trimmed = section.EditTitleText?.Trim();
                        section.IsEditingTitle = false;
                        if (!string.IsNullOrEmpty(trimmed))
                        {
                            vm.RenameTema(section.TemaId!, trimmed);
                        }
                        break;
                    }
                }
            }
        }
    }

    private void RoomView_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is RoomViewModel vm)
        {
            vm.DeselectAllNotes();
            vm.CancelAllNoteAdding();
            e.Handled = true;
        }
    }


    // ── Animations ──────────────────────────────────────
    public void AnimateEntrance()
    {
        if (!_dataService.Settings.AnimationsEnabled) 
            return;

        Dispatcher.UIThread.Post(() =>
        {
            // find all WrapPanels across all sections
            var panels = FindAllSectionPanels();
            int globalIndex = 0;

            foreach (var panel in panels)
            {
                foreach (var child in panel.GetVisualChildren())
                {
                    if (child is not Control c) 
                        continue;

                    c.Opacity = 0;
                    int delay = globalIndex * 80;

                    var fadeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(delay) };
                    fadeTimer.Tick += (s, e) =>
                    {
                        fadeTimer.Stop();
                        AnimateOpacity(c, 0, 1, 200);
                    };
                    fadeTimer.Start();
                    globalIndex++;
                }
            }
        }, DispatcherPriority.Loaded);
    }

    public void AnimateCardHide(CardViewModel card, Action? onHidden = null)
    {
        void Hide()
        {
            card.IsHidden = true;
            onHidden?.Invoke();
        }

        if (!_dataService.Settings.AnimationsEnabled || !_dataService.Settings.AnimSmoothHide)
        {
            Hide();
            return;
        }

        var container = FindCardContainer(card);
        if (container == null) { Hide(); return; }

        AnimateOpacity(container, 1, 0, 300, () =>
        {
            Hide();
            container.Opacity = 1;
        });
    }

    public void PulseAndHideCard(CardViewModel card)
    {
        var container = FindCardContainer(card);
        if (container == null) { card.IsHidden = true; return; }

        bool doPulse = _dataService.Settings.AnimationsEnabled && _dataService.Settings.AnimDonePulse;
        bool doFade = _dataService.Settings.AnimationsEnabled && _dataService.Settings.AnimSmoothHide;

        if (!doPulse && !doFade) { card.IsHidden = true; return; }

        var cardBorder = FindCardBorderInContainer(container);

        Action doHide = () =>
        {
            if (doFade)
                AnimateOpacity(container, 1, 0, 300, () => { card.IsHidden = true; container.Opacity = 1; });
            else
                card.IsHidden = true;
        };

        if (doPulse && cardBorder != null)
        {
            PulseDoneCard(cardBorder, doHide);
        }
        else
        {
            doHide();
        }
    }

    private void PulseDoneCard(Border cardBorder, Action? onComplete = null)
    {
        if (!_dataService.Settings.AnimationsEnabled || !_dataService.Settings.AnimDonePulse)
        {
            onComplete?.Invoke();
            return;
        }

        var green = GetBrushColor("GreenBrush");
        var rose = GetBrushColor("RoseBrush");

        var flashBrush = new SolidColorBrush(green);
        var originalBrush = cardBorder.BorderBrush;
        cardBorder.BorderBrush = flashBrush;

        // Animate color from green → rose
        int steps = 600 / 16;
        int currentStep = 0;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (s, e) =>
        {
            currentStep++;
            if (currentStep >= steps)
            {
                timer.Stop();
                cardBorder.BorderBrush = originalBrush;
                onComplete?.Invoke();
            }
            else
            {
                double t = (double)currentStep / steps;
                double eased = 1 - Math.Pow(1 - t, 2); // ease-out

                byte r = (byte)(green.R + (rose.R - green.R) * eased);
                byte g = (byte)(green.G + (rose.G - green.G) * eased);
                byte b = (byte)(green.B + (rose.B - green.B) * eased);

                flashBrush.Color = new Color(255, r, g, b);
            }
        };
        timer.Start();
    }


    // ── Ratio Bar ────────────────────────────────────────
    private void UpdateRatioBar(RoomViewModel vm)
    {
        RatioBarText.Inlines?.Clear();

        var muted = new SolidColorBrush(GetBrushColor("MutedBrush"));
        var green = new SolidColorBrush(GetBrushColor("GreenBrush"));
        var orange = new SolidColorBrush(GetBrushColor("OrangeBrush"));
        var yellow = new SolidColorBrush(GetBrushColor("YellowBrush"));

        const int barWidth = 48;
        var total = vm.DoneCardCount + vm.WipCardCount + vm.TodoCardCount;

        RatioBarText.Inlines!.Add(new Run("[") { Foreground = muted });

        if (total == 0)
        {
            RatioBarText.Inlines.Add(new Run(new string('·', barWidth)) { Foreground = muted });
        }
        else
        {
            var sections = new List<(int count, ISolidColorBrush brush)>();
            if (vm.DoneCardCount > 0) sections.Add((vm.DoneCardCount, green));
            if (vm.WipCardCount > 0) sections.Add((vm.WipCardCount, orange));
            if (vm.TodoCardCount > 0) sections.Add((vm.TodoCardCount, yellow));

            int separatorCount = sections.Count - 1;
            int dashSpace = barWidth - separatorCount;

            var dashCounts = new int[sections.Count];
            int assigned = 0;

            for (int i = 0; i < sections.Count; i++)
            {
                dashCounts[i] = Math.Max(1, (int)Math.Round((double)sections[i].count / total * dashSpace));
                assigned += dashCounts[i];
            }

            int drift = assigned - dashSpace;
            if (drift != 0)
            {
                int largestIdx = 0;
                for (int i = 1; i < dashCounts.Length; i++)
                    if (dashCounts[i] > dashCounts[largestIdx]) largestIdx = i;
                dashCounts[largestIdx] -= drift;
            }

            for (int i = 0; i < sections.Count; i++)
            {
                if (i > 0)
                    RatioBarText.Inlines.Add(new Run("│") { Foreground = muted });
                RatioBarText.Inlines.Add(new Run(new string('─', dashCounts[i]))
                { Foreground = sections[i].brush });
            }
        }

        RatioBarText.Inlines.Add(new Run("]") { Foreground = muted });
    }


    // ── Helpers ──────────────────────────────────────────
    private static void AnimateOpacity(Control target, double from, double to, int durationMs,
        Action? onComplete = null)
    {
        target.Opacity = from;
        int steps = Math.Max(1, durationMs / 16);
        double delta = (to - from) / steps;
        int currentStep = 0;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (s, e) =>
        {
            currentStep++;
            if (currentStep >= steps)
            {
                timer.Stop();
                target.Opacity = to;
                onComplete?.Invoke();
            }
            else
            {
                target.Opacity = from + (delta * currentStep);
            }
        };
        timer.Start();
    }

    private static Color GetBrushColor(string key)
    {
        if (Avalonia.Application.Current!.Resources.TryGetResource(key, null, out var res)
            && res is ISolidColorBrush brush)
            return brush.Color;
        return Colors.Gray;
    }

    private CardViewModel? FindCardViewModel(Visual element)
    {
        var current = element as Visual;
        while (current != null)
        {
            if (current is Control c && c.DataContext is CardViewModel cvm)
                return cvm;
            current = current.GetVisualParent();
        }
        return null;
    }

    private Border? FindCardBorder(Visual startElement)
    {
        var current = startElement as Visual;
        while (current != null)
        {
            if (current is Border b && b.BorderThickness.Left >= 1 && b.Bounds.Width > 100)
                return b;
            current = current.GetVisualParent();
        }
        return null;
    }

    private Border? FindCardBorderInContainer(Control container)
    {
        Border? result = null;
        WalkVisualTree(container, element =>
        {
            if (element is Border b && b.BorderThickness.Left >= 1 && b.Bounds.Width > 100)
            {
                result = b;
                return true;
            }
            return false;
        });
        return result;
    }

    private Control? FindCardContainer(CardViewModel card)
    {
        var panels = FindAllSectionPanels();

        foreach (var panel in panels)
        {
            foreach (var child in panel.GetVisualChildren())
            {
                if (child is Control c && c.DataContext == card)
                    return c;
            }
        }
        return null;
    }

    private List<WrapPanel> FindAllSectionPanels()
    {
        var result = new List<WrapPanel>();
        FindWrapPanelsRecursive(SectionItemsControl, result);
        return result;
    }

    private static void FindWrapPanelsRecursive(Visual parent, List<WrapPanel> results)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (child is WrapPanel wp)
            {
                results.Add(wp);
            }
            else
            {
                FindWrapPanelsRecursive(child, results);
            }
        }
    }

    private WrapPanel? FindSectionPanelForCards(Visual? cardVisual)
    {
        var current = cardVisual;
        while (current != null)
        {
            if (current is WrapPanel wp)
                return wp;
            current = current.GetVisualParent();
        }
        return null;
    }

    private TemaSectionViewModel? FindSectionForCard(Visual? cardVisual)
    {
        var current = cardVisual;
        while (current != null)
        {
            if (current is Control c && c.DataContext is TemaSectionViewModel section)
                return section;
            current = current.GetVisualParent();
        }
        return null;
    }

    private ItemsControl? FindSectionItemsControlForCard(Visual? cardVisual)
    {
        var current = cardVisual;
        while (current != null)
        {
            if (current is ItemsControl ic && (ic.Tag as string) == "SectionCards")
                return ic;
            current = current.GetVisualParent();
        }
        return null;
    }

    private TemaSectionViewModel? FindSectionContainingCard(CardViewModel card)
    {
        if (DataContext is not RoomViewModel vm)
            return null;

        return vm.Sections.FirstOrDefault(s => s.Cards.Contains(card));
    }

    private void PersistCardDragResult()
    {
        if (DataContext is not RoomViewModel vm || _draggedCardVm == null || _dragCurrentSection == null)
            return;

        if (_dragCurrentSection != _dragOriginalSection)
            vm.UpdateCardTemaId(_draggedCardVm.Id, _dragCurrentSection.TemaId);

        vm.PersistCurrentOrder();
    }

    private void RevertCardDrag()
    {
        if (_draggedCardVm == null || _dragOriginalSection == null || _dragOriginalIndex < 0)
            return;

        if (_dragCurrentSection != null && _dragCurrentSection != _dragOriginalSection)
        {
            _dragCurrentSection.Cards.Remove(_draggedCardVm);
            var idx = Math.Min(_dragOriginalIndex, _dragOriginalSection.Cards.Count);
            _dragOriginalSection.Cards.Insert(idx, _draggedCardVm);
        }
        else if (_dragCurrentSection == _dragOriginalSection)
        {
            var currentIdx = _dragCurrentSection.Cards.IndexOf(_draggedCardVm);
            if (currentIdx >= 0 && currentIdx != _dragOriginalIndex)
            {
                var targetIdx = Math.Min(_dragOriginalIndex, _dragCurrentSection.Cards.Count - 1);
                _dragCurrentSection.Cards.Move(currentIdx, targetIdx);
            }
        }
    }

    private TemaSectionViewModel? FindTemaSectionUnderPoint(DragEventArgs e)
    {
        if (e.Source is Control control)
        {
            var current = control as Visual;
            while (current != null)
            {
                if (current is Control c && c.DataContext is TemaSectionViewModel section)
                    return section;
                current = current.GetVisualParent();
            }
        }

        return null;
    }

    private static Visual? FindTaggedDescendant(Visual parent, string tag)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (child is Border b && (b.Tag as string) == tag)
                return b;
            if (child is Button btn && (btn.Tag as string) == tag)
                return btn;

            var result = FindTaggedDescendant(child, tag);
            if (result != null)
                return result;
        }

        return null;
    }

    private static void WalkVisualTree(Visual parent, Func<Visual, bool> callback)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (callback(child)) return;
            WalkVisualTree(child, callback);
        }
    }

    public void StartQuickAdd()
    {
        AddCardPanel.IsVisible = true;
        CboCardType.IsVisible = true;
        BtnToggleAddCard.IsVisible = false;
        Dispatcher.UIThread.Post(() =>
        {
            TxtAddCard.Focus();
            TxtAddCard.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    private void ToggleAddCard_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var showing = !AddCardPanel.IsVisible;
        AddCardPanel.IsVisible = showing;
        CboCardType.IsVisible = showing;
        BtnToggleAddCard.IsVisible = !showing;

        if (showing)
        {
            Dispatcher.UIThread.Post(() =>
            {
                TxtAddCard.Focus();
                TxtAddCard.SelectAll();
            }, DispatcherPriority.Loaded);
        }
    }

    private CardViewModel? FindCardViewModelFromVisual(Visual? element)
    {
        var current = element;
        while (current != null)
        {
            if (current is Control c && c.DataContext is CardViewModel cvm)
                return cvm;
            current = current.GetVisualParent();
        }
        return null;
    }
}