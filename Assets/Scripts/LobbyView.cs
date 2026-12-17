using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GetMentality
{
    internal sealed class LobbyView : VisualElement
    {
        private enum View
        {
            Lobby, Desk, Basement, Lock, OpenDrawer, Computer, Manual, Choice,
            Stairs, Generator, Reader, Boarding, Elevator
        }
        private const string Code = "3724";
        private const string NewspaperYear = "201234";
        private const string LaptopPassword = "15101314";
        private const string GeneratorCode = "0426";
        private readonly VisualElement slot;
        private readonly Func<bool> canAct;
        private readonly Action<string[]> dialogue;
        private readonly Image scene = new Image { scaleMode = ScaleMode.ScaleToFit };
        private readonly VisualElement targets = new VisualElement();
        private View current;
        private bool visitedDesk, inspectedComputer, loggedIn, typing;
        private bool visitedBasement, inspectedStairs, returnedFromBasement, inspectedDrawer, triedFade;
        private bool hasGuide, drawerOpen, hasKey, unlocked, powered, cardAccepted;
        internal bool CanUseCard => current == View.Reader && !cardAccepted && guideOverlay == null;
        internal bool EnteringPassword => typing && guideOverlay == null;
        private readonly Action<Action> addGuide;
        private VisualElement guideOverlay;
        private View? afterDialogue;
        private Button login;
        private VisualElement monitor;
        private Label display;
        private string digits;

        internal LobbyView(VisualElement keySlot, Action<Action> addGuide, Func<bool> available, Action<string[]> say)
        {
            slot = keySlot;
            this.addGuide = addGuide;
            canAct = available;
            dialogue = say;
            AddToClassList("ending-view");
            scene.AddToClassList("room");
            Add(scene);
            targets.style.position = Position.Absolute;
            scene.Add(targets);
            scene.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            Show(View.Lobby);
            Say("오랜만에 오니 좋네.", "자주 오고 싶은 곳은 아니지만.");
        }

        private void Say(params string[] text) => dialogue(text);

        internal void DialogueFinished()
        {
            if (!afterDialogue.HasValue) return;
            var next = afterDialogue.Value;
            afterDialogue = null;
            Show(next);
        }

        private void Fit()
        {
            var size = scene.contentRect.size;
            if (scene.image == null || !(size.x > 0 && size.y > 0)) return;
            var picture = new Vector2(scene.image.width, scene.image.height);
            picture *= Mathf.Min(size.x / picture.x, size.y / picture.y);
            targets.style.left = (size.x - picture.x) / 2;
            targets.style.top = (size.y - picture.y) / 2;
            targets.style.width = picture.x;
            targets.style.height = picture.y;
        }

        private Button Control(VisualElement parent, string title, Action action)
        {
            var button = new Button(() => { if (canAct()) action(); }) { text = title, focusable = false };
            parent.Add(button);
            return button;
        }

        private void Spot(string name, float x, float y, float w, float h, Action action, string text = "")
        {
            var button = Control(targets, text, action);
            button.name = name;
            button.AddToClassList("lobby-spot");
            button.style.left = Length.Percent(x);
            button.style.top = Length.Percent(y);
            button.style.width = Length.Percent(w);
            button.style.height = Length.Percent(h);
            if (text != "") button.AddToClassList("guide-paper");
        }

        private void Show(View view)
        {
            current = view;
            typing = false;
            Clear();
            Add(scene);
            targets.Clear();
            scene.image = Resources.Load<Texture2D>(view switch
            {
                View.Lobby or View.Choice => "Lobby",
                View.Basement or View.Stairs or View.Generator => "Basement",
                View.Lock => "DrawerClosed",
                View.OpenDrawer => "DrawerOpen",
                View.Reader => "CardReader",
                View.Boarding or View.Elevator => "ElevatorOpen",
                _ => "FrontDesk"
            });
            scene.uv = view == View.Elevator ? new Rect(.12f, .12f, .76f, .76f) : new Rect(0, 0, 1, 1);
            Fit();
            switch (view)
            {
                case View.Lobby:
                    Spot("소파", 0, 60, 15, 28, () => Say("순경 시절에 신세를 좀 졌지.", "돈 많은 회사는 소파도 고급이네."));
                    Spot("상자", 16, 61, 9, 18, Newspaper);
                    Spot("상자", 43, 58, 7, 19, Newspaper);
                    Spot("창문", 45, 0, 37, 41, () => Say("지겹게도 비가 내린다."));
                    if (powered)
                    {
                        var light = new Label("1") { pickingMode = PickingMode.Ignore };
                        light.AddToClassList("lift-light");
                        targets.Add(light);
                    }
                    Spot("엘리베이터", 28, 24, 11.5f, 53, () => Elevator(false));
                    Spot("카드 리더기", 39.5f, 40, 3, 18, () => Elevator(true));
                    Spot("안내 데스크", 52, 41, 30, 38, VisitDesk);
                    Spot("지하 계단", 88, 29, 11, 48, () =>
                    {
                        afterDialogue = View.Choice;
                        Say("문이 열려있다. 의도가 투명하네.");
                    });
                    if (returnedFromBasement && !hasGuide) Spot("건물 설계도", 55, 51, 7, 6, TakeGuide, "설계도");
                    break;
                case View.Choice:
                    var choice = Panel("B1   /   지하 계단");
                    Control(choice, "지하실로 들어간다", () => Show(View.Basement));
                    Control(choice, "로비에 머문다", () => Show(View.Lobby));
                    break;
                case View.Basement:
                    Spot("비상발전기실 문", 80, 24, 12, 28, Door);
                    Spot("발전기 제어반", 62, 28, 17, 15, InspectGenerator);
                    Spot("잠금 장치", 48, 27, 4, 10, Door);
                    Spot("계단", 20, 78, 55, 22, Stairs);
                    if (!visitedBasement)
                    {
                        visitedBasement = true;
                        Say("먼지가 가득하네. 쥐는 질색이야.");
                    }
                    break;
                case View.Stairs:
                    var stairs = Panel("B1   /   계단");
                    Control(stairs, "로비로 돌아갈까?", ReturnToLobby);
                    Control(stairs, "지하실에 머문다", () => Show(View.Basement));
                    break;
                case View.Generator:
                    DrawGenerator();
                    break;
                case View.Reader:
                    DrawReader();
                    break;
                case View.Boarding:
                    var boarding = Panel("1F   /   엘리베이터");
                    boarding.parent.AddToClassList("boarding");
                    Control(boarding, "엘리베이터에 탑승한다", () => Show(View.Elevator));
                    Control(boarding, "로비에 머문다", () => Show(View.Lobby));
                    break;
                case View.Elevator:
                    Spot("CCTV", 74, 3, 15, 23, () => Say("모든 곳에 눈이 달린 상대라...", "해볼만 해."));
                    break;
                case View.Desk:
                    Spot("노트북", 34, 0, 32, 41, InspectLaptop);
                    if (returnedFromBasement)
                    {
                        var screen = new Label(loggedIn ? "비상대책요령.txt" : "SIGN IN");
                        screen.pickingMode = PickingMode.Ignore;
                        screen.AddToClassList("desk-screen");
                        targets.Add(screen);
                    }
                    Spot("서랍", 43, 63, 41, 34, Drawer);
                    if (returnedFromBasement && !hasGuide) Spot("건물 설계도", 15, 17, 15, 20, TakeGuide, "건물 설계도");
                    break;
                case View.Computer:
                    Computer();
                    break;
                case View.Manual:
                    var manual = Panel("비상대책요령.txt");
                    manual.Add(new Label("비상발전기 가동 방법\n\n1. 안내 데스크 서랍에서 열쇠를 꺼낸다.\n\n2. 지하 1층 발전기실 문을 연다.\n\n3. 제어반에 암호를 입력하고 가동 버튼을 누른다.\n\n제어반 암호   " + GeneratorCode));
                    break;
                case View.Lock:
                    DrawKeypad();
                    break;
                case View.OpenDrawer:
                    Spot("발전기실 열쇠", 39, 31, 24, 23, TakeKey);
                    break;
            }
            if (view != View.Lobby)
                Control(this, view == View.Basement ? "계단   [ESC]" : "돌아가기   [ESC]", Back)
                    .AddToClassList("lobby-back");
        }

        private VisualElement Panel(string title)
        {
            var shade = new VisualElement();
            shade.AddToClassList("overlay");
            shade.style.alignItems = Align.Center;
            shade.style.justifyContent = Justify.Center;
            Add(shade);
            var panel = new VisualElement();
            panel.AddToClassList("lobby-panel");
            panel.Add(new Label(title));
            shade.Add(panel);
            return panel;
        }

        private void Newspaper() => Say("상자 안에 낡은 신문이 있다.", NewspaperYear + "년 x월 xx일 자살소동에 대한 기사", "이런일로 신문에 날 줄은 몰랐는데.");

        private void VisitDesk()
        {
            Show(View.Desk);
            if (visitedDesk) return;
            visitedDesk = true;
            Say("여기서 일하던 수잔씨와 좋은 추억을 쌓곤 했지.", "말 한번 섞어본적 없지만.");
        }

        private void InspectLaptop()
        {
            if (returnedFromBasement) Show(View.Computer);
            else Say("노트북이 꺼져 있다.");
        }

        private void Computer()
        {
            monitor = Panel(loggedIn ? "INFORMATION   /   01" : "STAFF   /   LOGIN");
            monitor.AddToClassList("laptop");
            if (loggedIn)
                Control(monitor, "비상대책요령.txt", () => Show(View.Manual));
            else
            {
                digits = "";
                login = Control(monitor, "암호 입력", () =>
                {
                    typing = true;
                    login.text = digits + "│";
                });
                login.AddToClassList("login-field");
                monitor.Add(new Label("ENTER   /   확인"));
            }
            Control(monitor, "FADE", () => Say("일종의 암호인가? 암호 선택은 오묘하네."))
                .AddToClassList("monitor-note");
            if (inspectedComputer) return;
            inspectedComputer = true;
            Say("또다른 디지털 자물쇠군.");
        }

        private void LoginKey(char key)
        {
            monitor.RemoveFromClassList("denied");
            if (key == '✓')
            {
                if (digits == LaptopPassword)
                {
                    loggedIn = true;
                    Show(View.Computer);
                    return;
                }
                monitor.AddToClassList("denied");
                if (digits == "FADE" && !triedFade)
                {
                    triedFade = true;
                    Say("메모지는 떼어도 상관없겠네.");
                }
                digits = "";
                login.text = "암호 오류   /   다시 입력";
                return;
            }
            if (key == '←') digits = digits.Substring(0, Math.Max(0, digits.Length - 1));
            else if (digits.Length < LaptopPassword.Length) digits += key;
            login.text = digits + "│";
        }

        private void Door()
        {
            if (!hasKey)
            {
                Say("잠겨있다. 아날로그 자물쇠도 질색이야.");
                return;
            }
            if (unlocked) { Say("잠금이 풀려 있다."); return; }
            unlocked = true;
            Say("열쇠가 돌아갔다. 비상발전기실 문이 열렸다.");
        }

        private void Stairs()
        {
            if (inspectedStairs) { Show(View.Stairs); return; }
            inspectedStairs = true;
            afterDialogue = View.Stairs;
            Say("계단 몇개 내려간다고 지하인가?");
        }

        private void ReturnToLobby()
        {
            var firstReturn = !returnedFromBasement;
            returnedFromBasement = true;
            Show(View.Lobby);
            if (firstReturn) Say(".....!", "안내데스크의 컴퓨터가 켜져있다.");
        }

        private void InspectGenerator()
        {
            if (powered) { Say("비상발전기가 가동 중이다."); return; }
            if (unlocked) afterDialogue = View.Generator;
            Say("엘리베이터의 심장이 여깄군.");
        }

        private void DrawGenerator()
        {
            var panel = Panel("B1   /   비상발전기");
            digits = "";
            display = new Label("— — — —");
            panel.Add(display);
            var keys = new VisualElement();
            keys.AddToClassList("generator-keys");
            panel.Add(keys);
            foreach (var key in "123456789*0←")
                Control(keys, key.ToString(), () => Press(key));
            Control(panel, "가동   [ENTER]", () => Press('✓'));
        }

        private void Elevator(bool reader)
        {
            if (!powered)
            {
                if (reader) Say("카드키를 찍어야 하는 모양이다.", "보안은 철저하네.", "외부인의 소행이 아니란건 이미 충분히 알고 있어.");
                else Say("작동을 멈춘 듯 하다.", "다시 작동시킬 방법이 없을까?");
                return;
            }
            if (cardAccepted) { Show(View.Boarding); return; }
            Show(View.Reader);
            Say("카드키를 사용할 수 있겠군.");
        }

        internal void UseCard()
        {
            if (!CanUseCard) return;
            cardAccepted = true;
            Show(View.Reader);
        }

        private void DrawReader()
        {
            var status = new VisualElement();
            status.AddToClassList("reader-status");
            status.EnableInClassList("accepted", cardAccepted);
            targets.Add(status);
            var shackle = new VisualElement();
            shackle.AddToClassList("shackle");
            status.Add(shackle);
            var body = new VisualElement();
            body.AddToClassList("lock-body");
            status.Add(body);
            status.Add(new Label(cardAccepted ? "OPEN" : "LOCKED"));
            if (cardAccepted)
                Control(targets, "문 열기", () => Show(View.Boarding)).AddToClassList("reader-action");
            else
            {
                var hint = new Label("[I]  인벤토리에서 카드키 선택");
                hint.AddToClassList("reader-action");
                targets.Add(hint);
            }
        }

        private void TakeGuide()
        {
            if (hasGuide) return;
            hasGuide = true;
            addGuide(OpenGuide);
            Show(current);
            OpenGuide();
            guideOverlay.Q(className: "lobby-panel").Insert(1, new Label("인벤토리에 보관했다. [I]"));
        }

        private void OpenGuide()
        {
            if (guideOverlay != null) return;
            var guide = Panel("건물 설계도");
            guideOverlay = guide.parent;
            AddFloor(1, "로비");
            AddFloor(3, "직원 휴무실");
            AddFloor(7, "경영, 인사팀");
            AddFloor(21, "관리층");
            AddFloor(31, "기계실");
            AddFloor(35, "편집, 취재부");
            AddFloor(42, "임원실");
            AddFloor(48, "국장실");
            AddFloor(49, "옥상");
            Control(guide, "접기   [ESC]", CloseGuide);

            void AddFloor(int floor, string destination)
            {
                var row = new VisualElement();
                row.AddToClassList("guide-floor");
                var number = new Label($"{floor}층");
                number.AddToClassList("floor-number");
                row.Add(number);
                row.Add(new Label(destination));
                guide.Add(row);
            }
        }

        private void CloseGuide()
        {
            guideOverlay.RemoveFromHierarchy();
            guideOverlay = null;
        }

        private void Drawer()
        {
            if (hasKey) Say("서랍은 비어 있다.");
            else if (drawerOpen) Show(View.OpenDrawer);
            else
            {
                Show(View.Lock);
                if (inspectedDrawer) return;
                inspectedDrawer = true;
                Say("얼마나 귀한게 있나 두고보자.");
            }
        }

        private void DrawKeypad()
        {
            digits = "";
            display = new Label("— — — —") { pickingMode = PickingMode.Ignore };
            display.AddToClassList("drawer-display");
            targets.Add(display);
            // Key centers on the 1671 x 941 closed drawer, relative to the fitted image.
            const string layout = "123456789*0#";
            for (var i = 0; i < layout.Length; i++)
            {
                var key = layout[i];
                Spot(key.ToString(), 78 + i % 3 * 4, 26 + i / 3 * 6.6f, 4, 6.6f, () => Press(key));
            }
            Spot("잠금 해제", 81, 54, 6, 10, () => Press('#'));
        }

        private void TakeKey()
        {
            if (hasKey) return;
            hasKey = true;
            var item = new Image
            {
                image = Resources.Load<Texture2D>("GeneratorKey"),
                scaleMode = ScaleMode.ScaleToFit,
                pickingMode = PickingMode.Ignore
            };
            item.AddToClassList("inventory-item");
            slot.Add(item);
            slot.tooltip = "비상발전기실 열쇠";
            Show(View.Desk);
            Say("비상발전기실 열쇠를 챙겼다.");
        }

        private void Press(char key)
        {
            display.RemoveFromClassList("denied");
            if (key == '✓' || key == '#')
            {
                if (current == View.Generator && digits == GeneratorCode)
                {
                    powered = true;
                    Show(View.Basement);
                    AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("LiftDing"), Vector3.zero);
                    Say("로비로 돌아가자.");
                    return;
                }
                if (current == View.Lock && digits == Code)
                {
                    drawerOpen = true;
                    Show(View.OpenDrawer);
                    return;
                }
                digits = "";
                display.text = "암호 오류";
                display.AddToClassList("denied");
                AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("DrawerError"), Vector3.zero);
                return;
            }
            if (key == '*') digits = "";
            else if (key == '←') digits = digits.Substring(0, Math.Max(0, digits.Length - 1));
            else if (digits.Length < Code.Length) digits += key;
            display.text = digits.PadRight(Code.Length, '—');
        }

        private void Back()
        {
            if (current == View.Basement) { Stairs(); return; }
            Show(current switch
            {
                View.Stairs or View.Generator => View.Basement,
                View.Elevator => View.Boarding,
                View.Manual => View.Computer,
                View.Lock or View.OpenDrawer or View.Computer => View.Desk,
                _ => View.Lobby
            });
        }

        internal void HandleInput(Keyboard keyboard)
        {
            if (guideOverlay != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) CloseGuide();
                return;
            }
            if (keyboard.escapeKey.wasPressedThisFrame && current != View.Lobby) Back();
            else if (current == View.Lock || current == View.Generator || typing)
            {
                Action<char> input = typing ? LoginKey : Press;
                if (typing)
                    for (var i = 0; i < 26; i++)
                        if (keyboard[Key.A + i].wasPressedThisFrame) input((char)('A' + i));
                for (var i = 0; i < 10; i++)
                    if (keyboard[i == 0 ? Key.Digit0 : Key.Digit1 + (i - 1)].wasPressedThisFrame ||
                        keyboard[Key.Numpad0 + i].wasPressedThisFrame)
                        input((char)('0' + i));
                if (keyboard.backspaceKey.wasPressedThisFrame) input('←');
                if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) input('✓');
            }
        }
    }
}
