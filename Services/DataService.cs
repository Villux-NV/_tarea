using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using tarea.Models;
using Tarea.Models;

namespace Tarea.Services 
{ 
    public class DataService
    {
        public static string AppFolder { get; private set; } = FolderFor("Tarea");
        public static bool IsTestMode { get; private set; }

        private static string FilePath => Path.Combine(AppFolder, "projects.json");

        private static string FolderFor(string name) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name);

        // Points the app at a separate data folder. Call before Load().
        // "fresh" wipes the test data only, so the next launch looks like a first run.
        public static void UseTestData(bool fresh)
        {
            IsTestMode = true;
            AppFolder = FolderFor("Tarea-Test");

            if (fresh && File.Exists(FilePath))
                File.Delete(FilePath);
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
        };

        private AppData _data = new();

        public IReadOnlyList<Room> Rooms => _data.Rooms.AsReadOnly();
        public IReadOnlyList<Card> Cards => _data.Cards.AsReadOnly();
        public AppSettings Settings => _data.Settings;


        // ── Lifecycle ──────────────────────────────────────────────
        public void Load()
        {
            EnsureFolder();

            if (!File.Exists(FilePath))
            {
                _data = CreateSeedData();
                Save();
                return;
            }

            try
            {
                var json = File.ReadAllText(FilePath);
                _data = JsonSerializer.Deserialize<AppData>(json, JsonOptions) ?? new AppData();
            }
            catch
            {
                // Corrupted file — start fresh but back up the old one
                var backup = FilePath + $".backup-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Copy(FilePath, backup, overwrite: true);
                _data = CreateSeedData();
                Save();
            }

            EnsureBuiltInCardTypes();
            EnsureStatusOrder();
            EnsureHiddenFlags();
        }

        public void Save()
        {
            EnsureFolder();
            var json = JsonSerializer.Serialize(_data, JsonOptions);
            File.WriteAllText(FilePath, json);
        }


        // ── Room CRUD ──────────────────────────────────────────────
        public Room AddRoom(string title, string color)
        {
            var maxOrder = _data.Rooms.Count > 0
                ? _data.Rooms.Max(r => r.Order) + 1
                : 0;

            var room = new Room(title, color, maxOrder);
            _data.Rooms.Add(room);
            Save();

            return room;
        }

        public void UpdateRoom(string id, string? title = null, string? color = null, string? description = null)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == id);
            if (room == null)
                return;

            if (title != null)
                room.Title = title;

            if (color != null)
                room.Color = color;

            if (description != null)
                room.Description = description;

            Save();
        }

        public void DeleteRoom(string id)
        {
            _data.Rooms.RemoveAll(r => r.Id == id);
            _data.Cards.RemoveAll(c => c.RoomId == id);
            ReorderRooms();
            Save();
        }

        public void ReorderRooms(List<string>? orderedIds = null)
        {
            if (orderedIds != null)
            {
                for (int i = 0; i < orderedIds.Count; i++)
                {
                    var room = _data.Rooms.FirstOrDefault(r => r.Id == orderedIds[i]);
                    if (room != null) room.Order = i;
                }
            }
            else
            {
                var sorted = _data.Rooms.OrderBy(r => r.Order).ToList();
                for (int i = 0; i < sorted.Count; i++)
                    sorted[i].Order = i;
            }
            Save();
        }


        // ── Card CRUD ──────────────────────────────────────────────
        public Card AddCard(string title, string roomId, string cardTypeId = "task")
        {
            var roomCards = _data.Cards.Where(c => c.RoomId == roomId).ToList();
            var maxOrder = roomCards.Count > 0
                ? roomCards.Max(c => c.Order) + 1
                : 0;

            var card = new Card(title, roomId, maxOrder)
            {
                Status = _data.Settings.DefaultCardStatus,
                CardTypeId = cardTypeId
            };

            _data.Cards.Add(card);
            Save();
            return card;
        }

        public void UpdateCard(string cardId, string? title = null,
            CardStatus? status = null,
            CardUrgency? urgency = null, DateTime? dueDate = null,
            bool clearDueDate = false, DateTime? completedAt = null,
            bool clearCompletedAt = false,
            string? temaId = null, bool clearTemaId = false, string? cardTypeId = null)
        {
            var card = GetCard(cardId);
            if (card == null)
                return;

            if (title != null)
                card.Title = title;
            if (status.HasValue)
                card.Status = status.Value;
            if (urgency.HasValue)
                card.Urgency = urgency.Value;
            if (dueDate.HasValue)
                card.DueDate = dueDate.Value;
            if (clearDueDate)
                card.DueDate = null;

            // CompletedAt — pass DateTime.Now to set, null clears via the status cycle logic
            if (completedAt.HasValue)
                card.CompletedAt = completedAt.Value;
            else if (status.HasValue && status.Value != CardStatus.Done)
                card.CompletedAt = null;

            if (temaId != null)
                card.TemaId = temaId;
            if (clearTemaId)
                card.TemaId = null;

            if (cardTypeId != null)
                card.CardTypeId = cardTypeId;

            Save();
        }

        public void DeleteCard(string id)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == id);
            if (card == null) return;

            var roomId = card.RoomId;
            _data.Cards.Remove(card);
            ReorderCards(roomId);
            Save();
        }

        public void MoveCard(string cardId, string newRoomId, int newOrder)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            if (card == null) return;

            var oldRoomId = card.RoomId;
            card.RoomId = newRoomId;
            card.Order = newOrder;

            // Reorder both source and target rooms
            ReorderCards(oldRoomId);
            ReorderCards(newRoomId);
            Save();
        }

        public void ReorderCards(string roomId, List<string>? orderedIds = null)
        {
            var roomCards = _data.Cards
                .Where(c => c.RoomId == roomId)
                .OrderBy(c => c.Order)
                .ToList();

            if (orderedIds != null)
            {
                for (int i = 0; i < orderedIds.Count; i++)
                {
                    var card = roomCards.FirstOrDefault(c => c.Id == orderedIds[i]);
                    if (card != null) card.Order = i;
                }
            }
            else
            {
                for (int i = 0; i < roomCards.Count; i++)
                    roomCards[i].Order = i;
            }
            // Don't call Save() here — callers handle it
        }

        public List<Card> GetCardsForRoom(string roomId)
        {
            return _data.Cards
                .Where(c => c.RoomId == roomId)
                .OrderBy(c => c.Order)
                .ToList();
        }


        // ── Note CRUD ──────────────────────────────────────────────
        public CardNote AddNote(string cardId, string text)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            if (card == null)
                return new CardNote();

            var maxOrder = card.Notes.Count > 0
                ? card.Notes.Max(n => n.Order) + 1
                : 0;

            var note = new CardNote(text, maxOrder);
            card.Notes.Add(note);
            Save();
            return note;
        }

        public void UpdateNote(string cardId, string noteId, string text)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            var note = card?.Notes.FirstOrDefault(n => n.Id == noteId);
            if (note == null)
                return;

            note.Text = text;
            Save();
        }

        public void MoveNote(string fromCardId, string toCardId, string noteId, int toIndex)
        {
            var fromCard = _data.Cards.FirstOrDefault(c => c.Id == fromCardId);
            var toCard = _data.Cards.FirstOrDefault(c => c.Id == toCardId);
            if (fromCard == null || toCard == null)
                return;

            var note = fromCard.Notes.FirstOrDefault(n => n.Id == noteId);
            if (note == null)
                return;

            fromCard.Notes.Remove(note);
            ReorderNotes(fromCard);

            note.Order = toIndex;
            toCard.Notes.Insert(Math.Min(toIndex, toCard.Notes.Count), note);
            ReorderNotes(toCard);

            Save();
        }

        public void ToggleNoteCrossedOut(string cardId, string noteId)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            var note = card?.Notes.FirstOrDefault(n => n.Id == noteId);
            if (note == null)
                return;

            note.IsCrossedOut = !note.IsCrossedOut;
            Save();
        }

        public void DeleteNote(string cardId, string noteId)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            if (card == null)
                return;

            card.Notes.RemoveAll(n => n.Id == noteId);
            ReorderNotes(card);
            Save();
        }

        public void ReorderNotes(string cardId, List<string>? orderedIds = null)
        {
            var card = _data.Cards.FirstOrDefault(c => c.Id == cardId);
            if (card == null)
                return;

            ReorderNotes(card, orderedIds);
            Save();
        }

        private void ReorderNotes(Card card, List<string>? orderedIds = null)
        {
            if (orderedIds != null)
            {
                for (int i = 0; i < orderedIds.Count; i++)
                {
                    var note = card.Notes.FirstOrDefault(n => n.Id == orderedIds[i]);
                    if (note != null)
                        note.Order = i;
                }
            }
            else
            {
                var sorted = card.Notes.OrderBy(n => n.Order).ToList();
                for (int i = 0; i < sorted.Count; i++)
                    sorted[i].Order = i;
            }
        }


        // ── Tema CRUD ──────────────────────────────────────────────
        public Tema AddTema(string roomId, string title)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == roomId);
            if (room == null)
                return new Tema();

            var maxOrder = room.Temas.Count > 0
                ? room.Temas.Max(t => t.Order) + 1
                : 0;

            var tema = new Tema
            {
                Title = title,
                Order = maxOrder,
                RoomId = roomId
            };

            room.Temas.Add(tema);
            Save();
            return tema;
        }

        public void UpdateTema(string roomId, string temaId, string title)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == roomId);
            var tema = room?.Temas.FirstOrDefault(t => t.Id == temaId);
            if (tema == null)
                return;

            tema.Title = title;
            Save();
        }

        public void DeleteTema(string roomId, string temaId)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == roomId);
            if (room == null)
                return;

            room.Temas.RemoveAll(t => t.Id == temaId);

            // unassign cards that were in this tema
            foreach (var card in _data.Cards.Where(c => c.RoomId == roomId && c.TemaId == temaId))
                card.TemaId = null;

            ReorderTemas(roomId);
            Save();
        }

        public void ReorderTemas(string roomId, List<string>? orderedIds = null)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == roomId);
            if (room == null)
                return;
            
            if (orderedIds != null)
            {
                for (int i = 0; i < orderedIds.Count; i++)
                {
                    var tema = room.Temas.FirstOrDefault(t => t.Id == orderedIds[i]);
                    if (tema != null)
                        tema.Order = i;
                }
            }
            else
            {
                var sorted = room.Temas.OrderBy(t => t.Order).ToList();
                for (int i = 0; i < sorted.Count; i++)
                    sorted[i].Order = i;
            }
        }

        public List<Tema> GetTemasForRoom(string roomId)
        {
            var room = _data.Rooms.FirstOrDefault(r => r.Id == roomId);
            return room?.Temas.OrderBy(t => t.Order).ToList() ?? new List<Tema>();
        }

        // ── Stats (for the footer) ─────────────────────────────────
        public int TotalCards => _data.Cards.Count;
        public int ActiveCards => _data.Cards.Count(c => c.Status != CardStatus.Done);
        public int DoneCards => _data.Cards.Count(c => c.Status == CardStatus.Done);


        // ── Card Types ──────────────────────────────────────────────
        public CardType? GetCardType(string cardTypeId)
        {
            return _data.Settings.CardTypes.FirstOrDefault(t => t.Id == cardTypeId)
                ?? _data.Settings.CardTypes.FirstOrDefault(t => t.Id == "task");
        }

        public CardType AddCardType(string name, bool showStatus, bool showUrgency, 
            bool showDueDate, bool showTitle = true,
            bool isStatusStatic = false, string? staticStatusId = null)
        {
            var cardType = new CardType
            {
                Name = name,
                IsBuiltIn = false,
                ShowStatus = showStatus,
                ShowUrgency = showUrgency,
                ShowDueDate = showDueDate,
                ShowTitle = showTitle,
                IsStatusStatic = isStatusStatic,
                StaticStatusId = staticStatusId,
            };

            _data.Settings.CardTypes.Add(cardType);
            Save();

            return cardType;
        }

        public void UpdateCardType(string id, string? name = null, bool? showStatus = null,
            bool? showUrgency = null, bool? showDueDate = null, bool? showTitle = null,
            bool? isStatusStatic = null, string? staticStatusId = null)
        {
            var cardType = _data.Settings.CardTypes.FirstOrDefault(t => t.Id == id);
            if (cardType == null || cardType.IsBuiltIn)
                return;

            if (name != null)
                cardType.Name = name;

            if (showStatus.HasValue)
                cardType.ShowStatus = showStatus.Value;

            if (showUrgency.HasValue)
                cardType.ShowUrgency = showUrgency.Value;

            if (showDueDate.HasValue)
                cardType.ShowDueDate = showDueDate.Value;

            if (showTitle.HasValue)
                cardType.ShowTitle = showTitle.Value;

            if (isStatusStatic.HasValue)
                cardType.IsStatusStatic = isStatusStatic.Value;

            if (staticStatusId != null)
                cardType.StaticStatusId = staticStatusId;

            Save();
        }

        public void DeleteCardType(string id)
        {
            var cardType = _data.Settings.CardTypes.FirstOrDefault(t => t.Id == id);
            if (cardType == null || cardType.IsBuiltIn)
                return;

            foreach (var card in _data.Cards.Where(c => c.CardTypeId == id))
            {
                card.CardTypeId = "task";
            }

            _data.Settings.CardTypes.Remove(cardType);
            Save();
        }


        // ── Custom Statuses ────────────────────────────────────────
        // All statuses, in the order cards cycle through them
        public List<CustomStatus> GetAllStatuses()
        {
            var statuses = new List<CustomStatus>
            {
                new() { Id = "todo", Label = Settings.TodoLabel, ColorHex = "#FBA824" },
                new() { Id = "wip", Label = Settings.WipLabel, ColorHex = "#00B3B0" },
                new() { Id = "done", Label = Settings.DoneLabel, ColorHex = "#7B832D" },
            };
            statuses.AddRange(Settings.CustomStatuses);
            return statuses.OrderBy(s => Settings.StatusOrder.IndexOf(s.Id)).ToList();
        }

        public static string GetStatusId(Card card) =>
            card.CustomStatusId ?? card.Status.ToString().ToLowerInvariant();

        public string GetStatusLabel(string statusId) =>
            GetAllStatuses().FirstOrDefault(s => s.Id == statusId)?.Label ?? Settings.TodoLabel;

        public string GetNextStatusId(Card card)
        {
            var order = Settings.StatusOrder;
            return order[(order.IndexOf(GetStatusId(card)) + 1) % order.Count];
        }

        public void SetCardStatus(string cardId, string statusId)
        {
            var card = GetCard(cardId);
            if (card == null)
                return;

            var (status, customId) = statusId switch
            {
                "todo" => (CardStatus.Todo, (string?)null),
                "wip" => (CardStatus.Wip, null),
                "done" => (CardStatus.Done, null),
                _ => (CardStatus.Wip, statusId)   // custom statuses count as in progress
            };

            card.Status = status;
            card.CustomStatusId = customId;
            card.CompletedAt = status == CardStatus.Done ? DateTime.Now : null;
            if (status != CardStatus.Done)
                card.IsHidden = false;
            Save();
        }


        // ── Hiding done cards ──────────────────────────────────────
        public void SetCardHidden(string cardId, bool hidden)
        {
            var card = GetCard(cardId);
            if (card == null || (card.IsHidden == true) == hidden)
                return;

            card.IsHidden = hidden;
            Save();
        }

        // Used when "auto-hide when done" is switched on
        public void HideDoneCards()
        {
            foreach (var card in _data.Cards.Where(c => c.Status == CardStatus.Done))
                card.IsHidden = true;
            Save();
        }

        // Cards saved before hiding was tracked follow the setting once
        private void EnsureHiddenFlags()
        {
            foreach (var card in _data.Cards)
                card.IsHidden ??= card.Status == CardStatus.Done && _data.Settings.HideOnComplete;
        }

        public void MoveStatus(int fromIndex, int toIndex)
        {
            var order = Settings.StatusOrder;
            if (fromIndex < 0 || fromIndex >= order.Count ||
                toIndex < 0 || toIndex >= order.Count ||
                fromIndex == toIndex)
                return;

            var id = order[fromIndex];
            order.RemoveAt(fromIndex);
            order.Insert(toIndex, id);
            Save();
        }

        public void AddCustomStatus(string label, string colorHex)
        {
            Settings.CustomStatuses.Add(new CustomStatus { Label = label, ColorHex = colorHex });
            EnsureStatusOrder();
            Save();
        }

        public void DeleteCustomStatus(string id)
        {
            Settings.CustomStatuses.RemoveAll(s => s.Id == id);
            Settings.StatusOrder.Remove(id);

            // cards sitting on this status fall back to wip
            foreach (var card in _data.Cards.Where(c => c.CustomStatusId == id))
                card.CustomStatusId = null;

            // card types locked to it go back to cycling
            foreach (var type in _data.Settings.CardTypes.Where(t => t.StaticStatusId == id))
            {
                type.IsStatusStatic = false;
                type.StaticStatusId = null;
            }

            Save();
        }

        // Keeps StatusOrder in step with the statuses that exist
        private void EnsureStatusOrder()
        {
            var order = _data.Settings.StatusOrder;
            var customIds = _data.Settings.CustomStatuses.Select(s => s.Id).ToList();
            var builtInIds = new[] { "todo", "wip", "done" };

            order.RemoveAll(id => !builtInIds.Contains(id) && !customIds.Contains(id));

            foreach (var id in builtInIds.Where(id => !order.Contains(id)).ToList())
                order.Add(id);

            // new custom statuses slot in just before done
            foreach (var id in customIds.Where(id => !order.Contains(id)).ToList())
                order.Insert(order.IndexOf("done"), id);
        }

        // ── Helpers ────────────────────────────────────────────────
        public Card? GetCard(string cardId)
        {
            return _data.Cards.FirstOrDefault(c => c.Id == cardId);
        }

        private static void EnsureFolder()
        {
            if (!Directory.Exists(AppFolder))
                Directory.CreateDirectory(AppFolder);
        }

        private void EnsureBuiltInCardTypes()
        {
            var types = _data.Settings.CardTypes;

            if (!types.Any(t => t.Id == "task"))
                types.Insert(0, CardType.CreateTask());

            if (!types.Any(t => t.Id == "note"))
                types.Insert(0, CardType.CreateNote());
        }

        private static AppData CreateSeedData()
        {
            var room = new Room("welcome to tarea", "#6366F1", 0)
            {
                Description = "a quick tour — try things out, then delete what you don't need"
            };

            // Temas (topics) group the cards inside a room
            var basics = new Tema("basics", room.Id, 0);
            var statuses = new Tema("statuses", room.Id, 1);
            room.Temas.Add(basics);
            room.Temas.Add(statuses);
            var cardTypes = new Tema("card types", room.Id, 2);
            room.Temas.Add(cardTypes);

            var settings = new AppSettings();

            // A sample custom status, placed before done in the cycle
            var review = new CustomStatus { Id = "review", Label = "REVIEW", ColorHex = "#8ECAE6" };
            settings.CustomStatuses.Add(review);
            settings.StatusOrder = new List<string> { "todo", "wip", review.Id, "done" };

            // A sample custom card type that stays locked to one status
            settings.CardTypes.Add(new CardType
            {
                Id = "feedback",
                Name = "feedback",
                ShowUrgency = false,
                ShowDueDate = false,
                IsStatusStatic = true,
                StaticStatusId = review.Id
            });

            // A sample custom type that drops the status badge
            settings.CardTypes.Add(new CardType
            {
                Id = "reminder",
                Name = "reminder",
                ShowStatus = false
            });

            var cards = new List<Card>
            {
                // Unassigned: shows at the top of the room
                new("start here", room.Id, 0)
                {
                    Notes = new List<CardNote>
                    {
                        new("drag /// to reorder cards", 0),
                        new("⟲ flips a card to see its details", 1),
                        new("+ add nota (below) makes a new card", 2),
                        new("S = settings, N = quick add, Esc = back", 3),
                    }
                },

                new("how the words fit", room.Id, 1)
                {
                    Notes = new List<CardNote>
                    {
                        new("casa (home) holds your salas (rooms)", 0),
                        new("a sala can be split into temas (topics)", 1),
                        new("fichas are cards, with or without temas", 2),
                        new("notas are the lines on a ficha", 3),
                        new("no tema? it stays up here, at ○", 4),
                    }
                },

                new("using notes", room.Id, 2)
                {
                    TemaId = basics.Id,
                    Status = CardStatus.Wip,
                    Urgency = CardUrgency.Low,
                    Notes = new List<CardNote>
                    {
                        new("+ adds a note, double-click edits it", 0),
                        new("hold a note to cross it out", 1),
                        new("crossed-out notes look like this", 2) { IsCrossedOut = true },
                        new("drag a note onto another card", 3),
                    }
                },

                new("urgency & due dates", room.Id, 3)
                {
                    TemaId = basics.Id,
                    Urgency = CardUrgency.High,
                    DueDate = DateTime.Today.AddDays(3),
                    Notes = new List<CardNote>
                    {
                        new("flip this card with ⟲", 0),
                        new("click urgency to change the tint", 1),
                        new("click the date to set or clear it", 2),
                        new("pick a tema to move it to a section", 3),
                    }
                },

                new("temas & markers", room.Id, 4)
                {
                    TemaId = basics.Id,
                    Notes = new List<CardNote>
                    {
                        new("+ add tema, then drag /// cards in", 0),
                        new("or pick a tema on a card's back", 1),
                        new("click a left marker to jump there", 2),
                        new("settings > topic marker positioning", 3),
                        new("proportional: follows page position", 4),
                        new("evenly spaced: equal gaps", 5),
                    }
                },

                new("cycle the status", room.Id, 5)
                {
                    TemaId = statuses.Id,
                    Status = CardStatus.Wip,
                    Notes = new List<CardNote>
                    {
                        new("click the badge below to cycle", 0),
                        new("REVIEW is a custom status", 1),
                        new("add your own: settings > + new status", 2),
                        new("drag them there to change the order", 3),
                    }
                },

                new("track your progress", room.Id, 6)
                {
                    TemaId = statuses.Id,
                    Status = CardStatus.Done,
                    Urgency = CardUrgency.Medium,
                    CompletedAt = DateTime.Now.AddDays(-1),
                    Notes = new List<CardNote>
                    {
                        new("hide a done card: ⟲ then hide", 0),
                        new("[x] in the bottom bar brings it back", 1),
                        new("settings can auto-hide done cards", 2),
                    }
                },

                // Note type: no title, status, urgency or date
                new("", room.Id, 7)
                {
                    TemaId = cardTypes.Id,
                    CardTypeId = "note",
                    Notes = new List<CardNote>
                    {
                        new("this is a note card: just notes", 0),
                        new("choose a card type next to the add box", 1),
                    }
                },

                new("locked status", room.Id, 8)
                {
                    TemaId = cardTypes.Id,
                    CardTypeId = "feedback",
                    Status = CardStatus.Wip,
                    CustomStatusId = review.Id,
                    Notes = new List<CardNote>
                    {
                        new("this feedback type stays on REVIEW", 0),
                        new("good for cards that never change", 1),
                    }
                },

                new("build your own", room.Id, 9)
                {
                    TemaId = cardTypes.Id,
                    CardTypeId = "reminder",
                    Urgency = CardUrgency.Low,
                    DueDate = DateTime.Today.AddDays(7),
                    Notes = new List<CardNote>
                    {
                        new("this reminder type has no status", 0),
                        new("settings > + new type", 1),
                        new("pick title, status, urgency, date", 2),
                    }
                },
            };

            return new AppData
            {
                Rooms = new List<Room> { room },
                Cards = cards,
                Settings = settings
            };
        }
    }
}
