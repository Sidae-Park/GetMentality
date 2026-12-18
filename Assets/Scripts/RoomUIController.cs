using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using UnityEngine.Video;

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
            "누군가의 방문이다.",
            "그 일 이후로 얼마나 시간이 흐른거지?",
            "우편물을 확인해볼까"
        };
        // Dialogue over the opened letter, before the ID card can be taken.
        [SerializeField, TextArea] private string[] letterLines =
        {
            "이건.....",
            "쥐새끼가 있었군.",
            ".......",
            "입장권은 잘 챙겨둬야지."
        };
        // Dialogue after the ID card is taken from the letter.
        [SerializeField, TextArea] private string[] cardLines =
        {
            "인벤토리에 사원증을 넣었다."
        };
        // Dialogue when the generator key is clicked in the inventory.
        [SerializeField, TextArea] private string[] inspectKeyLines =
        {
            "비상발전기실 열쇠다."
        };
        // Dialogue when the ID card is clicked in the inventory.
        [SerializeField, TextArea] private string[] inspectCardLines =
        {
            "그 녀석의 흔적이 남아있긴 할까?"
        };
        // ID card taped to the letter, as fractions of the letter image (x, y, width, height).
        [SerializeField] private Rect cardArea = new Rect(0.47f, 0.15f, 0.41f, 0.25f);
        // Dialogue shown after the letter has been read: edit these lines in the Inspector.
        [SerializeField, TextArea] private string[] afterLetterLines =
        {
            "......",
            "차키를 어디에 뒀더라."
        };
        // How long the letter takes to slide down to the centre of the screen.
        [SerializeField, Min(0.1f)] private float letterRevealSeconds = 1.5f;
        // Played after the letter dialogue ends, from Assets/StreamingAssets.
        [SerializeField] private string endingVideo = "Intro/realintro.mp4";
        // Seconds of black screen before the ending video starts.
        [SerializeField, Min(0)] private float endingDelaySeconds = 3f;
        [SerializeField, Min(1)] private float charactersPerSecond = 20f;
        // Clickable envelope on the desk, as fractions of the first room's image (x, y, width, height).
        [SerializeField] private Rect letterArea = new Rect(0.475f, 0.61f, 0.145f, 0.08f);

        public int CurrentRoomIndex { get; private set; }
        public bool IsInventoryOpen { get; private set; }
        public bool IsDialogueOpen => dialogueBox != null && lines != null && dialogueIndex < lines.Length;
        public bool IsLetterOpen => letterReveal >= 0;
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
        private string[] lines;
        private int dialogueIndex;
        private float typedCharacters;
        private VisualElement letter;
        private VisualElement letterView;
        private Image letterPaper;
        private Label letterHint;
        private float letterReveal = -1;
        private VisualElement cardSpot, inventoryGrid, mapView;
        private Button useCardButton;
        private bool cardTaken;
        private VisualElement endingView;
        private VideoPlayer endingPlayer;
        private RenderTexture endingTexture;
        private LobbyView lobby;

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
            lines = dialogueLines;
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
            inventoryGrid = Element(panel, "inventory-grid");
            for (var i = 0; i < Mathf.Max(3, inventorySlots); i++)
            {
                var slot = Element(inventoryGrid, "inventory-slot");
                slot.tooltip = $"Empty slot {i + 1}";
                slot.Add(new Label((i + 1).ToString("00")));
            }
            useCardButton = Button(panel, "사용하기", () =>
            {
                if (!cardTaken || IsDialogueOpen || lobby?.CanUseCard != true) return;
                SetInventoryOpen(false);
                lobby.UseCard();
            });
            useCardButton.AddToClassList("use-card");
            useCardButton.style.display = DisplayStyle.None;
            // The same always-visible control opens and closes the bottom-left tray.
            inventoryButton = Button(root, "INVENTORY  [I]  +", ToggleInventory);
            inventoryButton.AddToClassList("inventory-toggle");
            // Not focusable, so ENTER (e.g. the laptop password) cannot press it.
            inventoryButton.focusable = false;
            closeButton = inventoryButton;

            // Full-screen letter that slides down from above after the envelope is clicked.
            letterView = Element(root, "letter-view");
            letterPaper = new Image { image = Resources.Load<Texture2D>("LetterNote"), scaleMode = ScaleMode.ScaleToFit };
            letterPaper.AddToClassList("letter-paper");
            letterView.Add(letterPaper);
            // The ID card is part of the letter picture, so an invisible box sits on top of it.
            cardSpot = Element(letterPaper, "letter");
            cardSpot.RegisterCallback<ClickEvent>(_ => ClickCard());
            letterPaper.RegisterCallback<GeometryChangedEvent>(_ => PlaceCard());
            letterHint = new Label("[SPACE]");
            letterHint.AddToClassList("dialogue-hint");
            letterView.Add(letterHint);
            letterView.style.display = DisplayStyle.None;
            // Keep the inventory above the letter so the card can be seen in it.
            overlay.BringToFront();
            inventoryButton.BringToFront();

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
            if (keyboard == null || endingView != null) return;
            // The inventory can be opened at any time except during the ending video.
            if (keyboard.escapeKey.wasPressedThisFrame && mapView != null)
            {
                CloseMap();
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame && IsInventoryOpen)
            {
                SetInventoryOpen(false);
                return;
            }
            if (keyboard.iKey.wasPressedThisFrame && (IsInventoryOpen || lobby?.EnteringPassword != true))
            {
                ToggleInventory();
                return;
            }
            if (IsDialogueOpen)
            {
                UpdateDialogue(keyboard.spaceKey.wasPressedThisFrame);
                return;
            }
            if (IsInventoryOpen) return;
            if (lobby != null)
            {
                lobby.HandleInput(keyboard);
                return;
            }
            if (IsLetterOpen)
            {
                UpdateLetter(keyboard.spaceKey.wasPressedThisFrame);
                return;
            }
            if (keyboard.leftArrowKey.wasPressedThisFrame) Navigate(-1);
            else if (keyboard.rightArrowKey.wasPressedThisFrame) Navigate(1);
        }

        private void UpdateDialogue(bool spacePressed)
        {
            var line = lines[dialogueIndex];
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
            if (lines == afterLetterLines && !IsDialogueOpen) PlayEndingVideo();
            else if (!IsDialogueOpen) lobby?.DialogueFinished();
            RefreshLobbyCursor();
        }

        private void RefreshLobbyCursor()
        {
            lobby?.EnableInClassList("lobby-interactive", !IsDialogueOpen && !IsInventoryOpen);
            // Only the inventory UI stays visible while it is open.
            var back = lobby?.Q(className: "lobby-back");
            if (back != null) back.style.display = IsInventoryOpen ? DisplayStyle.None : DisplayStyle.Flex;
        }

        private void PlayEndingVideo()
        {
            SetInventoryOpen(false);
            endingView = Element(root, "ending-view");
            var picture = new Image { scaleMode = ScaleMode.ScaleToFit };
            picture.style.flexGrow = 1;
            endingView.Add(picture);
            Button(endingView, "SKIP   ▶▶", () => EnterLobby(endingPlayer)).AddToClassList("skip-button");
            endingPlayer = gameObject.AddComponent<VideoPlayer>();
            endingPlayer.playOnAwake = false;
            endingPlayer.isLooping = false;
            endingPlayer.source = VideoSource.Url;
            endingPlayer.url = Application.streamingAssetsPath.Replace('\\', '/') + "/" + endingVideo;
            endingPlayer.renderMode = VideoRenderMode.RenderTexture;
            endingPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
            endingPlayer.loopPointReached += EnterLobby;
            endingPlayer.errorReceived += (source, message) =>
            {
                Debug.LogWarning($"Intro video failed ({source.url}): {message}", this);
                EnterLobby(source);
            };
            endingView.schedule.Execute(() =>
            {
                if (endingPlayer != null && !endingPlayer.isPrepared) EnterLobby(endingPlayer);
            }).StartingIn(30000);
            var startAt = Time.unscaledTime + endingDelaySeconds;
            endingPlayer.prepareCompleted += source =>
            {
                endingTexture = new RenderTexture(Math.Max(1, (int)source.width), Math.Max(1, (int)source.height), 0, RenderTextureFormat.ARGB32);
                source.targetTexture = endingTexture;
                // Stay on the black screen until the delay has passed.
                var wait = Mathf.Max(0, startAt - Time.unscaledTime);
                endingView.schedule.Execute(() =>
                {
                    if (endingView == null || source != endingPlayer) return;
                    picture.image = endingTexture;
                    source.Play();
                }).StartingIn((long)(wait * 1000));
            };
            endingPlayer.Prepare();
        }

        private void EnterLobby(VideoPlayer source)
        {
            if (endingView == null || source != endingPlayer) return;
            endingView.RemoveFromHierarchy();
            endingView = null;
            source.loopPointReached -= EnterLobby;
            source.targetTexture = null;
            Destroy(source);
            endingPlayer = null;
            if (endingTexture != null) Destroy(endingTexture);
            endingTexture = null;
            room.style.display = DisplayStyle.None;
            root.EnableInClassList("image-room", true);
            lobby = new LobbyView(NextSlot, AddGuide, InspectKey, () => !IsDialogueOpen && !IsInventoryOpen,
                dialogue => { lines = dialogue; ShowDialogueLine(0); });
            root.Insert(root.IndexOf(overlay), lobby);
            RefreshLobbyCursor();
            RefreshNavigation();
        }

        // Items fill the inventory in the order they are picked up.
        private VisualElement NextSlot()
        {
            foreach (var slot in inventoryGrid.Children())
                if (slot.Q(className: "inventory-item") == null) return slot;
            return null;
        }

        private void AddGuide()
        {
            var slot = NextSlot();
            slot.tooltip = "안내도";
            var item = new Image { image = Resources.Load<Texture2D>("newmap"), scaleMode = ScaleMode.ScaleToFit };
            item.AddToClassList("inventory-item");
            item.RegisterCallback<ClickEvent>(_ => OpenMap());
            slot.Add(item);
        }

        // Enlarged map shown over the inventory; ESC returns to the inventory.
        private void OpenMap()
        {
            if (IsDialogueOpen || mapView != null) return;
            mapView = new Image { image = Resources.Load<Texture2D>("newmapinfo"), scaleMode = ScaleMode.ScaleToFit };
            mapView.AddToClassList("map-view");
            overlay.Add(mapView);
        }

        private void CloseMap()
        {
            mapView?.RemoveFromHierarchy();
            mapView = null;
        }

        private void RefreshLetter()
        {
            // Clickable in the first room after the dialogue, until it is clicked.
            var show = !IsDialogueOpen && !IsLetterClicked && CurrentRoomIndex == 0;
            letter.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) PlaceLetter();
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
            OpenLetter();
            LetterClicked?.Invoke();
        }

        private void OpenLetter()
        {
            letterReveal = 0;
            MoveLetter();
            letterHint.visible = false;
            letterView.style.display = DisplayStyle.Flex;
        }

        private void UpdateLetter(bool spacePressed)
        {
            if (letterReveal < 1)
            {
                // Slides down to the centre; Space cannot skip it.
                letterReveal = Mathf.Min(1, letterReveal + Time.deltaTime / letterRevealSeconds);
                MoveLetter();
                if (letterReveal < 1) return;
                // Fully shown: read the letter, then the card can be clicked.
                lines = letterLines;
                ShowDialogueLine(0);
                return;
            }
            // Space closes the letter only after the card has been taken.
            letterHint.visible = cardTaken;
            if (!cardTaken || !spacePressed) return;
            letterReveal = -1;
            letterView.style.display = DisplayStyle.None;
            lines = afterLetterLines;
            ShowDialogueLine(0);
        }

        private void PlaceCard()
        {
            // The letter is scaled to fit, so find where it is actually drawn.
            var size = letterPaper.contentRect.size;
            var image = letterPaper.image;
            if (image == null || !(size.x > 0 && size.y > 0)) return;
            var picture = new Vector2(image.width, image.height);
            picture *= Mathf.Min(size.x / picture.x, size.y / picture.y);
            var offset = (size - picture) / 2;
            cardSpot.style.left = offset.x + cardArea.x * picture.x;
            cardSpot.style.top = offset.y + cardArea.y * picture.y;
            cardSpot.style.width = cardArea.width * picture.x;
            cardSpot.style.height = cardArea.height * picture.y;
        }

        private void ClickCard()
        {
            // Only after the letter has been read, and only once.
            if (cardTaken || letterReveal < 1 || IsDialogueOpen || IsInventoryOpen) return;
            cardTaken = true;
            letterPaper.image = Resources.Load<Texture2D>("afterget");
            cardSpot.style.display = DisplayStyle.None;
            var slot = NextSlot();
            slot.tooltip = "사원증";
            var card = new Image { image = Resources.Load<Texture2D>("card"), scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            card.AddToClassList("inventory-item");
            slot.Add(card);
            slot.RegisterCallback<ClickEvent>(_ => InspectCard());
            lines = cardLines;
            ShowDialogueLine(0);
        }

        private void InspectKey()
        {
            if (IsDialogueOpen) return;
            lines = inspectKeyLines;
            ShowDialogueLine(0);
        }

        private void InspectCard()
        {
            // Not while another line is being shown, so the story order is kept.
            if (IsDialogueOpen) return;
            if (lobby?.CanUseCard == true)
            {
                useCardButton.style.display = DisplayStyle.Flex;
                return;
            }
            lines = inspectCardLines;
            ShowDialogueLine(0);
        }

        private void MoveLetter()
        {
            // Starts just above the screen and eases to a stop at the centre.
            var eased = 1 - Mathf.Pow(1 - letterReveal, 3);
            letterPaper.style.translate = new Translate(0, Length.Percent(-110 * (1 - eased)));
        }

        public void ToggleInventory() => SetInventoryOpen(!IsInventoryOpen);

        public void SetInventoryOpen(bool open)
        {
            if (overlay == null) return;
            var changed = IsInventoryOpen != open;
            IsInventoryOpen = open;
            if (!open) CloseMap();
            useCardButton.style.display = DisplayStyle.None;
            RefreshLobbyCursor();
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
            if (lobby != null || IsInventoryOpen || rooms == null || rooms.Length == 0) return;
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
            var allowed = lobby == null && rooms[CurrentRoomIndex].allowNavigation;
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
            lobby = null;
            cardTaken = false;
            IsLetterClicked = false;
            root?.Clear();
            overlay = null;
            dialogueBox = null;
            letter = null;
            letterView = null;
            letterPaper = null;
            letterHint = null;
            letterReveal = -1;
            cardSpot = null;
            inventoryGrid = null;
            mapView = null;
            endingView = null;
            if (endingPlayer != null) Destroy(endingPlayer);
            if (endingTexture != null) Destroy(endingTexture);
            if (document != null)
            {
                document.enabled = false;
                // Immediate, so OnEnable in the same frame (e.g. recompiling in Play mode) can add a new one.
                DestroyImmediate(document);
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


