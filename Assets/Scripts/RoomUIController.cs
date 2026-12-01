using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GetMentality
{
    /// <summary>Sketch HUD, inventory tray and bounded navigation between room views.</summary>
    public sealed class RoomUIController : MonoBehaviour
    {
        [Serializable]
        public sealed class RoomView
        {
            public string title;
            [TextArea] public string description;
            public Color background = new Color(0.98f, 0.97f, 0.95f);
            public Texture2D image;
            public bool allowNavigation = true;
        }

        [SerializeField] private RoomView[] rooms =
        {
            new RoomView { title = "Study", description = "A quiet desk. Your journey begins here.", background = new Color(0.98f, 0.97f, 0.95f) },
            new RoomView { title = "Living room", description = "Take a breath and look around.", background = new Color(0.95f, 0.97f, 0.98f) },
            new RoomView { title = "Entrance", description = "The door leads to your next adventure.", background = new Color(0.96f, 0.98f, 0.95f) }
        };
        [SerializeField, Min(1)] private int inventorySlots = 10;
        [SerializeField] private bool showHand = true;
        // Opening dialogue: add more lines here (or in the Inspector) to extend it.
        [SerializeField, TextArea] private string[] dialogueLines =
        {
            "-누군가의 방문이다.",
            "-그 일 이후로 얼마나 시간이 흐른거지?"
        };
        [SerializeField, Min(1)] private float charactersPerSecond = 20f;
        // Clickable envelope on the desk, as fractions of the first room's image (x, y, width, height).
        [SerializeField] private Rect letterArea = new Rect(0.475f, 0.61f, 0.145f, 0.08f);

        public int CurrentRoomIndex { get; private set; }
        public bool IsInventoryOpen { get; private set; }
        public bool IsDialogueOpen => dialogueBox != null && dialogueIndex < dialogueLines.Length;
        public event Action<int> RoomChanged;
        public event Action<bool> InventoryChanged;
        public bool IsLetterClicked { get; private set; }
        public event Action LetterClicked;

        private UIDocument document;
        private PanelSettings panelSettings;
        private VisualElement root, overlay;
        private Image room;
        private Button previous, next, inventoryButton, closeButton;
        private VisualElement dialogueBox;
        private Label dialogueText, dialogueHint;
        private int dialogueIndex;
        private float typedCharacters;
        private VisualElement letter;
        private IVisualElementScheduledItem sparkle;

        private void OnEnable()
        {
            if (rooms == null || rooms.Length == 0)
            {
                Debug.LogError("Room UI needs at least one room.", this);
                enabled = false;
                return;
            }

            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.themeStyleSheet = Resources.Load<ThemeStyleSheet>("RoomTheme");
            panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panelSettings.referenceResolution = new Vector2Int(1280, 720);
            panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            panelSettings.match = 0.5f;
            document = gameObject.AddComponent<UIDocument>();
            document.panelSettings = panelSettings;
            root = document.rootVisualElement;
            var stylesheet = Resources.Load<StyleSheet>("RoomUI");
            if (stylesheet != null) root.styleSheets.Add(stylesheet);
            BuildUI();
            CurrentRoomIndex = Mathf.Clamp(CurrentRoomIndex, 0, rooms.Length - 1);
            RefreshRoom();
            SetInventoryOpen(false);
            ShowDialogueLine(0);
        }

        private void BuildUI()
        {
            root.AddToClassList("app");
            room = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            room.AddToClassList("room");
            root.Add(room);

            // The envelope is part of the room picture, so an invisible box sits on top of it.
            letter = Element(room, "letter");
            letter.RegisterCallback<ClickEvent>(_ => ClickLetter());
            room.RegisterCallback<GeometryChangedEvent>(_ => PlaceLetter());
            sparkle = letter.schedule.Execute(() => letter.ToggleInClassList("letter-glow")).Every(600);
            sparkle.Pause();

            if (showHand)
            {
                var hand = new SketchGraphic(SketchGraphic.Shape.Hand);
                hand.AddToClassList("hand");
                root.Add(hand);
            }

            previous = Button(root, "", () => Navigate(-1));
            previous.AddToClassList("arrow");
            previous.AddToClassList("arrow-left");
            previous.tooltip = "Previous room [Left]";
            previous.Add(new SketchGraphic(SketchGraphic.Shape.LeftArrow));
            next = Button(root, "", () => Navigate(1));
            next.AddToClassList("arrow");
            next.AddToClassList("arrow-right");
            next.tooltip = "Next room [Right]";
            next.Add(new SketchGraphic(SketchGraphic.Shape.RightArrow));

            overlay = Element(root, "overlay");
            overlay.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target == overlay) SetInventoryOpen(false);
            });
            var panel = Element(overlay, "inventory-panel");
            var grid = Element(panel, "inventory-grid");
            for (var i = 0; i < Mathf.Max(1, inventorySlots); i++)
            {
                var slot = Element(grid, "inventory-slot");
                slot.tooltip = $"Empty slot {i + 1}";
                slot.Add(new Label((i + 1).ToString("00")));
            }
            // The same always-visible control opens and closes the bottom-left tray.
            inventoryButton = Button(root, "INVENTORY  [I]  +", ToggleInventory);
            inventoryButton.AddToClassList("inventory-toggle");
            closeButton = inventoryButton;

            // Added last so the dialogue box is drawn above everything else.
            dialogueBox = Element(root, "dialogue-box");
            dialogueText = new Label();
            dialogueText.AddToClassList("dialogue-text");
            dialogueBox.Add(dialogueText);
            dialogueHint = new Label("[SPACE]");
            dialogueHint.AddToClassList("dialogue-hint");
            dialogueBox.Add(dialogueHint);
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (IsDialogueOpen)
            {
                UpdateDialogue(keyboard.spaceKey.wasPressedThisFrame);
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame && IsInventoryOpen)
            {
                SetInventoryOpen(false);
                return;
            }
            if (keyboard.iKey.wasPressedThisFrame)
            {
                ToggleInventory();
                return;
            }
            if (IsInventoryOpen) return;
            if (keyboard.leftArrowKey.wasPressedThisFrame) Navigate(-1);
            else if (keyboard.rightArrowKey.wasPressedThisFrame) Navigate(1);
        }

        private void UpdateDialogue(bool spacePressed)
        {
            var line = dialogueLines[dialogueIndex];
            if (typedCharacters < line.Length)
            {
                // Typewriter effect; the first Space finishes the current line at once.
                typedCharacters = spacePressed ? line.Length : typedCharacters + charactersPerSecond * Time.deltaTime;
                var shown = Mathf.Min(line.Length, (int)typedCharacters);
                dialogueText.text = line.Substring(0, shown);
                dialogueHint.visible = shown == line.Length;
                return;
            }
            if (spacePressed) ShowDialogueLine(dialogueIndex + 1);
        }

        private void ShowDialogueLine(int index)
        {
            dialogueIndex = index;
            typedCharacters = 0;
            dialogueText.text = "";
            dialogueHint.visible = false;
            dialogueBox.style.display = IsDialogueOpen ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshLetter();
        }

        private void RefreshLetter()
        {
            // Sparkles in the first room after the dialogue, until it is clicked.
            var show = !IsDialogueOpen && !IsLetterClicked && CurrentRoomIndex == 0;
            letter.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show)
            {
                PlaceLetter();
                sparkle.Resume();
            }
            else
            {
                sparkle.Pause();
                letter.RemoveFromClassList("letter-glow");
            }
        }

        private void PlaceLetter()
        {
            // The picture is scaled to fit, so find where it is actually drawn on screen.
            var size = room.contentRect.size;
            if (room.image == null || !(size.x > 0 && size.y > 0)) return;
            var picture = new Vector2(room.image.width, room.image.height);
            picture *= Mathf.Min(size.x / picture.x, size.y / picture.y);
            var offset = (size - picture) / 2;
            letter.style.left = offset.x + letterArea.x * picture.x;
            letter.style.top = offset.y + letterArea.y * picture.y;
            letter.style.width = letterArea.width * picture.x;
            letter.style.height = letterArea.height * picture.y;
        }

        private void ClickLetter()
        {
            if (IsLetterClicked) return;
            IsLetterClicked = true;
            RefreshLetter();
            Debug.Log("Letter clicked.", this);
            LetterClicked?.Invoke();
        }

        public void ToggleInventory() => SetInventoryOpen(!IsInventoryOpen);

        public void SetInventoryOpen(bool open)
        {
            if (overlay == null) return;
            var changed = IsInventoryOpen != open;
            IsInventoryOpen = open;
            overlay.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshNavigation();
            inventoryButton.text = open ? "INVENTORY  [I]  −" : "INVENTORY  [I]  +";
            inventoryButton.EnableInClassList("inventory-open", open);
            if (open) closeButton.Focus();
            else if (changed) inventoryButton.Focus();
            if (changed) InventoryChanged?.Invoke(open);
        }

        public void Navigate(int direction)
        {
            if (IsInventoryOpen || rooms == null || rooms.Length == 0) return;
            if (!rooms[CurrentRoomIndex].allowNavigation) return;
            var target = Mathf.Clamp(CurrentRoomIndex + Math.Sign(direction), 0, rooms.Length - 1);
            if (target == CurrentRoomIndex) return;
            CurrentRoomIndex = target;
            RefreshRoom();
            RoomChanged?.Invoke(CurrentRoomIndex);
        }

        private void RefreshRoom()
        {
            var view = rooms[CurrentRoomIndex];
            room.image = view.image;
            room.style.backgroundColor = view.image != null ? Color.black : view.background;
            root.EnableInClassList("image-room", view.image != null);
            RefreshNavigation();
            if (dialogueBox != null) RefreshLetter();
        }

        private void RefreshNavigation()
        {
            var allowed = rooms[CurrentRoomIndex].allowNavigation;
            var display = allowed ? DisplayStyle.Flex : DisplayStyle.None;
            previous.style.display = display;
            next.style.display = display;
            previous.SetEnabled(allowed && !IsInventoryOpen && CurrentRoomIndex > 0);
            next.SetEnabled(allowed && !IsInventoryOpen && CurrentRoomIndex < rooms.Length - 1);
        }

        private static VisualElement Element(VisualElement parent, string className)
        {
            var element = new VisualElement();
            element.AddToClassList(className);
            parent.Add(element);
            return element;
        }

        private static Button Button(VisualElement parent, string text, Action action)
        {
            var button = new Button(action) { text = text };
            parent.Add(button);
            return button;
        }

        private void OnDisable()
        {
            IsInventoryOpen = false;
            root?.Clear();
            overlay = null;
            dialogueBox = null;
            letter = null;
            sparkle = null;
            if (document != null)
            {
                document.enabled = false;
                Destroy(document);
            }
            if (panelSettings != null) Destroy(panelSettings);
        }
    }
    /// <summary>Resolution-independent line drawings for the sketch HUD.</summary>
    internal sealed class SketchGraphic : VisualElement
    {
        internal enum Shape { Hand, LeftArrow, RightArrow }
        private readonly Shape shape;

        internal SketchGraphic(Shape shape)
        {
            this.shape = shape;
            pickingMode = PickingMode.Ignore;
            style.flexGrow = 1;
            generateVisualContent += Draw;
        }

        private void Draw(MeshGenerationContext context)
        {
            var width = contentRect.width;
            var height = contentRect.height;
            if (width <= 0 || height <= 0) return;
            var pen = context.painter2D;
            pen.strokeColor = new Color(0.16f, 0.18f, 0.17f);
            pen.fillColor = new Color(0.98f, 0.97f, 0.94f, 0.96f);
            pen.lineWidth = 2.5f;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            Vector2 Point(float x, float y) => new Vector2(x * width, y * height);

            if (shape != Shape.Hand)
            {
                var left = shape == Shape.LeftArrow;
                pen.BeginPath();
                pen.MoveTo(Point(left ? 0.2f : 0.8f, 0.5f));
                pen.LineTo(Point(left ? 0.78f : 0.22f, 0.12f));
                pen.LineTo(Point(left ? 0.78f : 0.22f, 0.88f));
                pen.ClosePath();
                pen.Fill();
                pen.Stroke();
                return;
            }

            // Outline of an open right hand, normalized to its bounds.
            pen.BeginPath();
            pen.MoveTo(Point(0.23f, 1.05f));
            Curve(pen, width, height, 0.26f, 0.96f, 0.30f, 0.89f, 0.31f, 0.82f);
            Curve(pen, width, height, 0.26f, 0.72f, 0.12f, 0.58f, 0.10f, 0.48f);
            Curve(pen, width, height, 0.06f, 0.34f, 0.13f, 0.32f, 0.17f, 0.42f);
            Curve(pen, width, height, 0.20f, 0.49f, 0.26f, 0.53f, 0.33f, 0.57f);
            Curve(pen, width, height, 0.42f, 0.45f, 0.43f, 0.25f, 0.44f, 0.10f);
            Curve(pen, width, height, 0.44f, 0.00f, 0.49f, -0.01f, 0.52f, 0.10f);
            Curve(pen, width, height, 0.55f, 0.22f, 0.52f, 0.36f, 0.53f, 0.43f);
            Curve(pen, width, height, 0.55f, 0.50f, 0.61f, 0.27f, 0.65f, 0.13f);
            Curve(pen, width, height, 0.67f, 0.03f, 0.74f, 0.02f, 0.74f, 0.14f);
            Curve(pen, width, height, 0.74f, 0.25f, 0.66f, 0.43f, 0.67f, 0.47f);
            Curve(pen, width, height, 0.69f, 0.52f, 0.77f, 0.31f, 0.81f, 0.20f);
            Curve(pen, width, height, 0.85f, 0.11f, 0.91f, 0.13f, 0.88f, 0.24f);
            Curve(pen, width, height, 0.87f, 0.34f, 0.80f, 0.46f, 0.80f, 0.51f);
            Curve(pen, width, height, 0.86f, 0.49f, 0.91f, 0.33f, 0.92f, 0.30f);
            Curve(pen, width, height, 0.97f, 0.22f, 1.00f, 0.30f, 0.98f, 0.40f);
            Curve(pen, width, height, 0.96f, 0.56f, 0.87f, 0.69f, 0.82f, 0.77f);
            Curve(pen, width, height, 0.79f, 0.87f, 0.78f, 0.97f, 0.77f, 1.05f);
            pen.ClosePath();
            pen.Fill();
            pen.Stroke();
            pen.lineWidth = 1.4f;
            pen.BeginPath();
            pen.MoveTo(Point(0.37f, 0.64f));
            Curve(pen, width, height, 0.48f, 0.67f, 0.52f, 0.77f, 0.48f, 0.84f);
            pen.MoveTo(Point(0.52f, 0.58f));
            Curve(pen, width, height, 0.63f, 0.56f, 0.71f, 0.60f, 0.77f, 0.63f);
            pen.Stroke();
        }

        private static void Curve(Painter2D pen, float width, float height,
            float ax, float ay, float bx, float by, float cx, float cy)
        {
            pen.BezierCurveTo(new Vector2(ax * width, ay * height),
                new Vector2(bx * width, by * height), new Vector2(cx * width, cy * height));
        }
    }
}


