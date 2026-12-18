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
            Stairs, DoorLock, Generator, Reader, Boarding, Elevator
        }
        private const string Code = "3724";
        private const string NewspaperYear = "20XX";
        private const string LaptopPassword = "15101314";
        private readonly Func<VisualElement> nextSlot;
        private readonly Func<bool> canAct;
        private readonly Action<string[]> dialogue;
        private readonly Image scene = new Image { scaleMode = ScaleMode.ScaleToFit };
        private readonly VisualElement targets = new VisualElement();
        private View current;
        private bool visitedDesk, inspectedComputer, loggedIn, typing;
        private bool visitedBasement, returnedFromBasement, inspectedDrawer, triedFade;
        private bool hasGuide, drawerOpen, hasKey, unlocked, powered, cardAccepted, leverOn;
        private readonly bool[] breakers = new bool[3];
        internal bool CanUseCard => current == View.Reader && !cardAccepted;
        internal bool EnteringPassword => typing;
        private readonly Action addGuide, inspectKey;
        private View? afterDialogue;
        private bool ending, ended;
        private GameObject engine;
        private Button login;
        private VisualElement monitor;
        private static AudioClip beep;
        private string digits;

        internal LobbyView(Func<VisualElement> nextSlot, Action addGuide, Action inspectKey, Func<bool> available, Action<string[]> say)
        {
            this.nextSlot = nextSlot;
            this.addGuide = addGuide;
            this.inspectKey = inspectKey;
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
            if (ending)
            {
                // The game ends 3 seconds after the last line.
                ending = false;
                schedule.Execute(EndGame).StartingIn(3000);
                return;
            }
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

        private Button Spot(string name, float x, float y, float w, float h, Action action, string text = "")
        {
            var button = Control(targets, text, action);
            button.name = name;
            button.AddToClassList("lobby-spot");
            button.style.left = Length.Percent(x);
            button.style.top = Length.Percent(y);
            button.style.width = Length.Percent(w);
            button.style.height = Length.Percent(h);
            if (text != "") button.AddToClassList("guide-paper");
            return button;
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
                View.Lobby or View.Choice => returnedFromBasement && !hasGuide ? "newlobby" : "Lobby",
                View.Basement or View.Stairs => "Basement",
                View.DoorLock => unlocked ? "dooropen" : "doorlock",
                View.Generator => "bal",
                View.Computer => loggedIn ? "newback" : "FrontDesk",
                View.Manual => "newbacktxt",
                View.Lock => "DrawerClosed",
                View.OpenDrawer => "DrawerOpen",
                View.Reader => "newcardread",
                View.Boarding or View.Elevator => "newele",
                _ => "FrontDesk"
            });
            scene.uv = view == View.Elevator ? new Rect(.12f, .12f, .76f, .76f) : new Rect(0, 0, 1, 1);
            Fit();
            switch (view)
            {
                case View.Lobby:
                    Spot("소파", 0, 60, 15, 28, () => Say("순경 시절에 신세를 좀 졌지.", "역시 돈 많은 회사는 소파도 고급이야."));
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
                        Say("문이 열려있다.");
                    });
                    if (returnedFromBasement && !hasGuide) Spot("안내도", 54, 83, 10, 11, TakeGuide);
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
                        Say("지하실도 나쁘지 않네.");

                    }
                    break;
                case View.Stairs:
                    var stairs = Panel("B1   /   계단");
                    Control(stairs, "로비로 돌아간다", ReturnToLobby);
                    Control(stairs, "지하실에 머문다", () => Show(View.Basement));
                    break;
                case View.DoorLock:
                    if (!unlocked) Spot("자물쇠", 24, 49, 10, 22, Unlock);
                    else Spot("발전기실 문", 30, 2, 56, 95, () => Show(View.Generator));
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
                    Control(boarding, "엘리베이터에 탑승한다", () =>
                    {
                        StopEngine();
                        PlayElevator();
                        Show(View.Elevator);
                    });
                    Control(boarding, "로비에 머문다", () => Show(View.Lobby));
                    break;
                case View.Elevator:
                    // The line plays by itself 3 seconds after boarding.
                    schedule.Execute(() =>
                    {
                        if (current != View.Elevator) return;
                        ending = true;
                        Say("모든 곳에 눈이 달린 상대라...", "해볼만 해.");
                    }).StartingIn(3000);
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
                    break;
                case View.Computer:
                    Computer();
                    break;
                case View.Lock:
                    DrawKeypad();
                    break;
                case View.OpenDrawer:
                    Spot("발전기실 열쇠", 39, 31, 24, 23, TakeKey);
                    break;
            }
            // Moving between places uses the button; close-ups of the same place return with ESC.
            if (view is View.Desk or View.Basement or View.Elevator)
                Control(this, "돌아가기   [ESC]", Back)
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
            Say("여기서 일하던 수잔씨와 좋은 추억이 많았는데...", "말 한번 섞어본적 없지만.");
        }

        private void InspectLaptop()
        {
            if (returnedFromBasement) Show(View.Computer);
            else Say("노트북이 꺼져 있다.");
        }

        private void Computer()
        {
            if (loggedIn)
            {
                Spot("비상 상황 대책.txt", 0, 1, 10, 13, () => Show(View.Manual));
                return;
            }
            monitor = Panel("STAFF   /   LOGIN");
            monitor.AddToClassList("laptop");
            digits = "";
            login = Control(monitor, "암호 입력", () =>
            {
                typing = true;
                login.text = digits + "│";
            });
            login.AddToClassList("login-field");
            monitor.Add(new Label("ENTER   /   확인"));
            Control(monitor, "FADE", () => Say("노트북 보안은 엉망이네. 암호 선택도 매니악 해."))
                .AddToClassList("monitor-note");
            if (inspectedComputer) return;
            inspectedComputer = true;
            Say("디지털 자물쇠도 질색이야.");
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
                    Say("쓸모없는 메모지는 떼버려도 되겠네.", "......", "메모 뒷편에 문구가 적혀있다.", "'4 X 3 = C'", "구구단도 모르는 겉멋쟁이가 만든 암호다.");
                }
                digits = "";
                login.text = "암호 오류   /   다시 입력";
                return;
            }
            if (key == '←') digits = digits.Substring(0, Math.Max(0, digits.Length - 1));
            else if (digits.Length < LaptopPassword.Length) digits += key;
            login.text = digits + "│";
        }

        private void Door() => Show(View.DoorLock);

        private void Unlock()
        {
            if (!hasKey)
            {
                Say("잠겨있다. 구멍에 맞는 열쇠를 찾아보자.");
                return;
            }
            unlocked = true;
            AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("dooropening"), Vector3.zero);
            Show(View.DoorLock);
            Say("열쇠가 돌아갔다. 비상발전기실 문이 열렸다.");
        }

        private void Stairs() => Say("계단 몇개 내려갔다고 지하인가?");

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

        // Manual: 1) three MAIN POWER breakers up, 2) main lever ON, 3) green button.
        private void DrawGenerator()
        {
            if (powered) return;
            for (var i = 0; i < breakers.Length; i++)
            {
                var index = i;
                var breaker = Spot($"차단기 {i + 1}", 31 + i * 3, 38, 3, 14, () => Breaker(index));
                breaker.text = breakers[i] ? "▲" : "▼";
                breaker.AddToClassList("generator-state");
            }
            var lever = Spot("메인 레버", 77, 27, 12, 38, Lever);
            lever.text = leverOn ? "ON" : "OFF";
            lever.AddToClassList("generator-state");
            Spot("초록색 버튼", 57, 48, 4.5f, 8, StartGenerator);
        }

        private void Breaker(int index)
        {
            Play("switch");
            if (leverOn) { Overload(); return; }
            breakers[index] = !breakers[index];
            Show(View.Generator);
        }

        private void Lever()
        {
            Play("switch");
            if (Array.IndexOf(breakers, false) >= 0) { Overload(); return; }
            leverOn = true;
            Show(View.Generator);
        }

        private void StartGenerator()
        {
            Play("button");
            if (!leverOn) { Overload(); return; }
            powered = true;
            StartEngine();
            Show(View.Basement);
            AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("LiftDing"), Vector3.zero);
            Say("엘리베이터가 가동됐다.", "로비로 돌아가자.");
        }

        // Engine sound from the generator start until boarding the elevator.
        private void StartEngine()
        {
            var clip = Resources.Load<AudioClip>("engine");
            if (clip == null) return;
            clip.LoadAudioData();
            // Start-up once (0~1.5s), then loop the steady part (1.5~6s) without the fade-out.
            const float loopStart = 1.5f, loopEnd = 6f;
            var from = (int)(loopStart * clip.frequency);
            var count = (int)((loopEnd - loopStart) * clip.frequency);
            var data = new float[count * clip.channels];
            clip.GetData(data, from);
            var loop = AudioClip.Create("EngineLoop", count, clip.channels, clip.frequency, false);
            loop.SetData(data, 0);
            engine = new GameObject("Engine");
            var start = AudioSettings.dspTime + 0.1;
            var intro = engine.AddComponent<AudioSource>();
            intro.clip = clip;
            intro.volume = 0.5f;
            intro.PlayScheduled(start);
            intro.SetScheduledEndTime(start + loopStart);
            var hum = engine.AddComponent<AudioSource>();
            hum.clip = loop;
            hum.loop = true;
            hum.volume = 0.5f;
            hum.PlayScheduled(start + loopStart);
        }

        // 2D source: about twice as loud as before, skipping the 2 seconds of silence at the start.
        private static void PlayElevator()
        {
            var clip = Resources.Load<AudioClip>("elevator");
            if (clip == null) return;
            clip.LoadAudioData();
            var source = new GameObject("ElevatorSound").AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = 0.2f;
            source.time = 2f;
            source.Play();
            UnityEngine.Object.Destroy(source.gameObject, clip.length);
        }

        private void StopEngine()
        {
            if (engine != null) UnityEngine.Object.Destroy(engine);
            engine = null;
        }

        private static void Play(string clip) =>
            AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>(clip), Vector3.zero);

        private void Overload()
        {
            Array.Clear(breakers, 0, breakers.Length);
            leverOn = false;
            Show(View.Generator);
            AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("DrawerError"), Vector3.zero);
            Say("순서가 틀렸다. 처음부터 다시 하자.");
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
            Say("카드키를 사용할 수 있겠어.");
        }

        internal void UseCard()
        {
            if (!CanUseCard) return;
            cardAccepted = true;
            AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("beep"), Vector3.zero);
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
        }

        private void TakeGuide()
        {
            if (hasGuide) return;
            hasGuide = true;
            addGuide();
            Show(current);
            Say("층별 안내도를 인벤토리에 넣었다. ");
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
            var slot = nextSlot();
            slot.Add(item);
            slot.tooltip = "비상발전기실 열쇠";
            slot.RegisterCallback<ClickEvent>(_ => inspectKey());
            Show(View.Desk);
            Say("비상발전기실 열쇠를 인벤토리에 넣었다.");
        }

        private void Press(char key)
        {
            Beep();
            if (key == '✓' || key == '#')
            {
                if (current == View.Lock && digits == Code)
                {
                    drawerOpen = true;
                    Show(View.OpenDrawer);
                    return;
                }
                digits = "";
                AudioSource.PlayClipAtPoint(Resources.Load<AudioClip>("DrawerError"), Vector3.zero);
                return;
            }
            if (key == '*') digits = "";
            else if (key == '←') digits = digits.Substring(0, Math.Max(0, digits.Length - 1));
            else if (digits.Length < Code.Length) digits += key;
        }

        private static void Beep()
        {
            if (beep == null)
            {
                const int rate = 44100;
                var samples = new float[rate / 12];
                for (var i = 0; i < samples.Length; i++)
                    samples[i] = Mathf.Sin(2 * Mathf.PI * 1500 * i / rate) * 0.3f * (1 - (float)i / samples.Length);
                beep = AudioClip.Create("Beep", samples.Length, 1, rate, false);
                beep.SetData(samples, 0);
            }
            AudioSource.PlayClipAtPoint(beep, Vector3.zero);
        }

        private void Back()
        {
            if (current == View.Basement) { Show(View.Stairs); return; }
            Show(current switch
            {
                View.Stairs or View.DoorLock => View.Basement,
                View.Generator => View.DoorLock,
                View.Elevator => View.Boarding,
                View.Manual => View.Computer,
                View.Lock or View.OpenDrawer or View.Computer => View.Desk,
                _ => View.Lobby
            });
        }

        private void EndGame()
        {
            ended = true;
            var fade = new VisualElement();
            fade.AddToClassList("game-end");
            parent.Add(fade);
            fade.schedule.Execute(() => fade.AddToClassList("shown")).StartingIn(50);
        }

        internal void HandleInput(Keyboard keyboard)
        {
            if (ended) return;
            if (keyboard.escapeKey.wasPressedThisFrame && current != View.Lobby) Back();
            else if (current == View.Lock || typing)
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
