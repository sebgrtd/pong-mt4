using System;
using System.Collections.Generic;
using MMPong;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class MMPongApp : MonoBehaviour
{
    const int DefaultPort = 7777;
    const int NoClaim = 0;

    readonly MMPongServer server = new MMPongServer();
    readonly MMPongClient client = new MMPongClient();
    readonly Dictionary<int, GameObject> bonusObjects = new Dictionary<int, GameObject>();

    GameObject worldRoot;
    GameObject connectionPanel;
    GameObject leftPaddle;
    GameObject rightPaddle;
    GameObject topPaddle;
    GameObject bottomPaddle;
    GameObject ball;
    GameObject scoreboardPanel;
    readonly Text[] scoreboardNameTexts = new Text[4];
    readonly Text[] scoreboardScoreTexts = new Text[4];
    Text statusText;
    Text playersText;
    GameObject phasePanel;
    Text phaseTitleText;
    Text phaseBodyText;
    Text phaseButtonText;
    Button phaseButton;
    Button phaseDisconnectButton;
    InputField nameInput;
    InputField ipInput;
    InputField portInput;

    readonly Text[] sideTexts = new Text[4];
    readonly Button[] sideButtons = new Button[4];

    PongSnapshot latestSnapshot;

    float renderLerp = 24f;
    bool autoplayEnabled = false;

    void Start()
    {
#if !UNITY_EDITOR
        Screen.SetResolution(800, 600, FullScreenMode.Windowed);
#endif
        Application.runInBackground = true;
        BuildWorld();
        BuildUi();
        ApplySnapshot(new PongSnapshot());
    }

    void Update()
    {
        if (Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame)
        {
            autoplayEnabled = !autoplayEnabled;
        }

        PongSide localSide = GetLocalSide();
        int direction = ReadDirection(localSide);
        int claimBonusId = ReadClaimBonusId();

        if (server.IsRunning)
            server.Tick(Time.deltaTime);

        if (client.IsRunning)
            client.Tick(Time.deltaTime, direction, claimBonusId);

        if (client.LatestSnapshot != null)
            ApplySnapshot(client.LatestSnapshot);

        UpdateStatus(localSide, direction, claimBonusId);
    }

    void OnDestroy()
    {
        ClearBonusObjects();
        client.Dispose();
        server.Dispose();
    }

    void OnApplicationQuit()
    {
        ClearBonusObjects();
        client.Dispose();
        server.Dispose();
    }

    void BuildWorld()
    {
        Camera.main?.gameObject.SetActive(false);

        worldRoot = new GameObject("MMPong Board");

        var cameraObject = new GameObject("MMPong Camera");
        var cameraComponent = cameraObject.AddComponent<Camera>();
        cameraComponent.orthographic = true;
        cameraComponent.orthographicSize = 5.9f;
        cameraComponent.clearFlags = CameraClearFlags.SolidColor;
        cameraComponent.backgroundColor = new Color(0.035f, 0.045f, 0.06f);
        cameraObject.transform.position = new Vector3(0f, 0f, -10f);

        leftPaddle = AttachToWorld(CreateCube("Left Paddle", new Vector3(-MMPongSimulation.VerticalPaddleX, 0f, 0f), new Vector3(0.22f, 1.7f, 0.2f), new Color(0.15f, 0.75f, 1f)));
        rightPaddle = AttachToWorld(CreateCube("Right Paddle", new Vector3(MMPongSimulation.VerticalPaddleX, 0f, 0f), new Vector3(0.22f, 1.7f, 0.2f), new Color(1f, 0.38f, 0.28f)));
        topPaddle = AttachToWorld(CreateCube("Top Paddle", new Vector3(0f, MMPongSimulation.HorizontalPaddleY, 0f), new Vector3(2.1f, 0.22f, 0.2f), new Color(0.65f, 0.9f, 0.25f)));
        bottomPaddle = AttachToWorld(CreateCube("Bottom Paddle", new Vector3(0f, -MMPongSimulation.HorizontalPaddleY, 0f), new Vector3(2.1f, 0.22f, 0.2f), new Color(0.95f, 0.55f, 1f)));
        ball = AttachToWorld(CreateSphere("Ball", Vector3.zero, new Vector3(0.36f, 0.36f, 0.36f), new Color(1f, 0.96f, 0.62f)));

        AttachToWorld(CreateCube("Center Line Vertical", Vector3.zero, new Vector3(0.04f, MMPongSimulation.ArenaHalfHeight * 2f, 0.05f), new Color(0.16f, 0.18f, 0.23f)));
        AttachToWorld(CreateCube("Center Line Horizontal", Vector3.zero, new Vector3(MMPongSimulation.ArenaHalfWidth * 2f, 0.04f, 0.05f), new Color(0.16f, 0.18f, 0.23f)));

        AttachToWorld(CreateCube("Top Goal Hint", new Vector3(0f, MMPongSimulation.ArenaHalfHeight + 0.08f, 0f), new Vector3(MMPongSimulation.ArenaHalfWidth * 2f, 0.05f, 0.05f), new Color(0.18f, 0.22f, 0.28f)));
        AttachToWorld(CreateCube("Bottom Goal Hint", new Vector3(0f, -MMPongSimulation.ArenaHalfHeight - 0.08f, 0f), new Vector3(MMPongSimulation.ArenaHalfWidth * 2f, 0.05f, 0.05f), new Color(0.18f, 0.22f, 0.28f)));
        AttachToWorld(CreateCube("Left Goal Hint", new Vector3(-MMPongSimulation.ArenaHalfWidth - 0.08f, 0f, 0f), new Vector3(0.05f, MMPongSimulation.ArenaHalfHeight * 2f, 0.05f), new Color(0.18f, 0.22f, 0.28f)));
        AttachToWorld(CreateCube("Right Goal Hint", new Vector3(MMPongSimulation.ArenaHalfWidth + 0.08f, 0f, 0f), new Vector3(0.05f, MMPongSimulation.ArenaHalfHeight * 2f, 0.05f), new Color(0.18f, 0.22f, 0.28f)));

        var lightObject = new GameObject("MMPong Light");
        var light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.25f;
        lightObject.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
    }

    void BuildUi()
    {
        EnsureEventSystem();

        var canvasObject = new GameObject("MMPong UI");
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvasObject.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        canvasObject.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null)
            font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        // Build scoreboard panel centered at top
        scoreboardPanel = new GameObject("Scoreboard Panel");
        scoreboardPanel.transform.SetParent(canvasObject.transform, false);
        RectTransform sbRect = scoreboardPanel.AddComponent<RectTransform>();
        sbRect.anchorMin = new Vector2(0.5f, 1f);
        sbRect.anchorMax = new Vector2(0.5f, 1f);
        sbRect.pivot = new Vector2(0.5f, 1f);
        sbRect.anchoredPosition = new Vector2(0f, -12f);
        sbRect.sizeDelta = new Vector2(436f, 48f);

        Color[] paddleColors = {
            new Color(0.15f, 0.75f, 1f),    // Left: Light Blue
            new Color(1f, 0.38f, 0.28f),    // Right: Coral/Orange
            new Color(0.65f, 0.9f, 0.25f),   // Top: Lime Green
            new Color(0.95f, 0.55f, 1f)     // Bottom: Lavender/Pink
        };

        string[] sideNames = { "Left", "Right", "Top", "Bottom" };

        for (int i = 0; i < 4; i++)
        {
            float xPos = i * 112f;

            // Card container
            var cardObj = new GameObject(sideNames[i] + " Card");
            cardObj.transform.SetParent(scoreboardPanel.transform, false);
            var borderImage = cardObj.AddComponent<Image>();
            borderImage.color = new Color(0.15f, 0.23f, 0.35f, 1f); // slate border
            RectTransform cardRect = cardObj.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0f, 1f);
            cardRect.anchorMax = new Vector2(0f, 1f);
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.anchoredPosition = new Vector2(xPos, 0f);
            cardRect.sizeDelta = new Vector2(100f, 48f);

            // Card background
            var bgObj = new GameObject("Background");
            bgObj.transform.SetParent(cardObj.transform, false);
            var bgImage = bgObj.AddComponent<Image>();
            bgImage.color = new Color(0.08f, 0.11f, 0.17f, 0.98f); // deep dark background
            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.pivot = new Vector2(0.5f, 0.5f);
            bgRect.anchoredPosition = Vector2.zero;
            bgRect.sizeDelta = new Vector2(-2f, -2f); // 1px border

            // Top color bar
            var barObj = new GameObject("Color Bar");
            barObj.transform.SetParent(cardObj.transform, false);
            var barImage = barObj.AddComponent<Image>();
            barImage.color = paddleColors[i];
            RectTransform barRect = barObj.GetComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0.5f, 1f);
            barRect.anchoredPosition = new Vector2(0f, -1f);
            barRect.sizeDelta = new Vector2(-2f, 3f);

            // Name / Side Text
            Text nameText = CreateText(cardObj.transform, "Name", font, 11, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(90f, 14f));
            nameText.color = new Color(0.58f, 0.64f, 0.74f, 1f); // slate-400
            scoreboardNameTexts[i] = nameText;

            // Score Text
            Text scoreValueText = CreateText(cardObj.transform, "Score", font, 20, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(90f, 22f));
            scoreValueText.color = Color.white;
            scoreboardScoreTexts[i] = scoreValueText;
        }

        scoreboardPanel.SetActive(false);

        playersText = CreateText(canvasObject.transform, "Players", font, 14, TextAnchor.UpperLeft, new Vector2(1f, 1f), new Vector2(-16f, -70f), new Vector2(230f, 180f));
        statusText = CreateText(canvasObject.transform, "Status", font, 14, TextAnchor.LowerLeft, new Vector2(0f, 0f), new Vector2(16f, 16f), new Vector2(880f, 44f));
        statusText.color = new Color(0.58f, 0.64f, 0.74f, 1f);

        connectionPanel = CreatePanel(canvasObject.transform, "Connection Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(328f, 160f));
        RectTransform connectionRect = connectionPanel.GetComponent<RectTransform>();
        connectionRect.pivot = new Vector2(0.5f, 0.5f);
        CreateLabel(connectionPanel.transform, "MMPong UDP 4 sides", font, new Vector2(12f, -10f), 18);

        nameInput = CreateInput(connectionPanel.transform, font, "Pseudo", new Vector2(12f, -42f), "Player");
        ipInput = CreateInput(connectionPanel.transform, font, "Server IP", new Vector2(12f, -78f), "127.0.0.1");
        portInput = CreateInput(connectionPanel.transform, font, "Port", new Vector2(188f, -78f), DefaultPort.ToString());
        portInput.contentType = InputField.ContentType.IntegerNumber;

        Button hostBtn = CreateButton(connectionPanel.transform, font, "Host", new Vector2(16f, -114f), StartHost);
        StyleButton(hostBtn, new Color(0.1f, 0.6f, 0.4f, 1f));
        
        Button joinBtn = CreateButton(connectionPanel.transform, font, "Join", new Vector2(120f, -114f), JoinServer);
        StyleButton(joinBtn, new Color(0.02f, 0.52f, 0.88f, 1f));

        Button discBtn = CreateButton(connectionPanel.transform, font, "Disconnect", new Vector2(224f, -114f), Disconnect);
        StyleButton(discBtn, new Color(0.47f, 0.55f, 0.67f, 1f));

        phasePanel = CreatePanel(canvasObject.transform, "Phase Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(500f, 380f));
        RectTransform phaseRect = phasePanel.GetComponent<RectTransform>();
        phaseRect.pivot = new Vector2(0.5f, 0.5f);
        phaseTitleText = CreateText(phasePanel.transform, "Phase Title", font, 28, TextAnchor.UpperCenter, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(390f, 44f));
        phaseBodyText = CreateText(phasePanel.transform, "Phase Body", font, 15, TextAnchor.UpperLeft, new Vector2(0f, 1f), new Vector2(20f, -76f), new Vector2(200f, 220f));
        phaseBodyText.color = Color.white;
        
        phaseButton = CreateButton(phasePanel.transform, font, "Start", new Vector2(260f, -320f), OnPhaseButtonClicked);
        StyleButton(phaseButton, new Color(0.1f, 0.6f, 0.4f, 1f));
        phaseButtonText = phaseButton.GetComponentInChildren<Text>();
        
        phaseDisconnectButton = CreateButton(phasePanel.transform, font, "Leave", new Vector2(380f, -320f), Disconnect);
        StyleButton(phaseDisconnectButton, new Color(0.8f, 0.25f, 0.25f, 1f));
        
        phasePanel.SetActive(false);

        string[] sideNames = { "Left", "Right", "Top", "Bottom" };
        for (int i = 0; i < 4; i++)
        {
            PongSide side = (PongSide)i;
            float yPos = -76f - (i * 45f);

            var rowObj = new GameObject(sideNames[i] + " Row");
            rowObj.transform.SetParent(phasePanel.transform, false);
            RectTransform rowRect = rowObj.AddComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(0f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(240f, yPos);
            rowRect.sizeDelta = new Vector2(240f, 36f);

            Text sideText = CreateText(rowObj.transform, "Label", font, 14, TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(150f, 30f));
            sideText.color = Color.white;
            sideTexts[i] = sideText;

            Button sideBtn = CreateButton(rowObj.transform, font, "Claim", new Vector2(160f, 0f), () => OnClaimButtonClicked(side));
            RectTransform btnRect = sideBtn.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0f, 0.5f);
            btnRect.anchorMax = new Vector2(0f, 0.5f);
            btnRect.pivot = new Vector2(0f, 0.5f);
            btnRect.anchoredPosition = new Vector2(160f, 0f);
            btnRect.sizeDelta = new Vector2(70f, 26f);
            StyleButton(sideBtn, new Color(0.02f, 0.52f, 0.88f, 1f));

            sideButtons[i] = sideBtn;
        }
    }

    void StartHost()
    {
        try
        {
            Disconnect();
            int port = ReadPort();
            server.Start(port);
            client.Start("127.0.0.1", port, ReadName(), PongSide.None);
            ApplySnapshot(new PongSnapshot());
        }
        catch (Exception ex)
        {
            SetStatus("Host failed: " + ex.Message);
        }
    }

    void JoinServer()
    {
        try
        {
            Disconnect();
            client.Start(ipInput.text.Trim(), ReadPort(), ReadName(), PongSide.None);
            ApplySnapshot(new PongSnapshot());
        }
        catch (Exception ex)
        {
            SetStatus("Join failed: " + ex.Message);
        }
    }

    void Disconnect()
    {
        client.Stop();
        server.Stop();
        latestSnapshot = null;
        ClearBonusObjects();
        ApplySnapshot(new PongSnapshot());
    }

    void OnPhaseButtonClicked()
    {
        if (!client.IsJoined || latestSnapshot == null)
            return;

        if (latestSnapshot.Phase == PongGamePhase.GameOver)
            client.RequestRestart();
        else if (latestSnapshot.Phase == PongGamePhase.Lobby)
            client.RequestStart();
    }

    void ApplySnapshot(PongSnapshot snapshot)
    {
        latestSnapshot = snapshot;
        float factor = 1f - Mathf.Exp(-renderLerp * Time.deltaTime);

        leftPaddle.transform.position = Vector3.Lerp(leftPaddle.transform.position, new Vector3(-MMPongSimulation.VerticalPaddleX, snapshot.LeftPaddleY, 0f), factor);
        rightPaddle.transform.position = Vector3.Lerp(rightPaddle.transform.position, new Vector3(MMPongSimulation.VerticalPaddleX, snapshot.RightPaddleY, 0f), factor);
        topPaddle.transform.position = Vector3.Lerp(topPaddle.transform.position, new Vector3(snapshot.TopPaddleX, MMPongSimulation.HorizontalPaddleY, 0f), factor);
        bottomPaddle.transform.position = Vector3.Lerp(bottomPaddle.transform.position, new Vector3(snapshot.BottomPaddleX, -MMPongSimulation.HorizontalPaddleY, 0f), factor);
        ball.transform.position = Vector3.Lerp(ball.transform.position, new Vector3(snapshot.BallX, snapshot.BallY, 0f), factor);

        SyncBonusObjects(snapshot);
        UpdateScoreboard(snapshot);
        UpdatePlayersText(snapshot);
        UpdateScreenState(snapshot);
        UpdatePhasePanel(snapshot);
    }

    void SyncBonusObjects(PongSnapshot snapshot)
    {
        var activeIds = new HashSet<int>();
        for (int i = 0; i < snapshot.Bonuses.Count; i++)
        {
            PongBonusInfo bonus = snapshot.Bonuses[i];
            activeIds.Add(bonus.Id);

            if (!bonusObjects.TryGetValue(bonus.Id, out GameObject obj))
            {
                obj = CreateSphere("Bonus " + bonus.Id, new Vector3(bonus.X, bonus.Y, 0f), new Vector3(0.48f, 0.48f, 0.48f), new Color(1f, 0.82f, 0.15f));
                AttachToWorld(obj);
                bonusObjects.Add(bonus.Id, obj);
            }

            obj.transform.position = new Vector3(bonus.X, bonus.Y, 0f);
        }

        var staleIds = new List<int>();
        foreach (int id in bonusObjects.Keys)
        {
            if (!activeIds.Contains(id))
                staleIds.Add(id);
        }

        for (int i = 0; i < staleIds.Count; i++)
        {
            int id = staleIds[i];
            if (bonusObjects.TryGetValue(id, out GameObject obj) && obj != null)
                Destroy(obj);
            bonusObjects.Remove(id);
        }
    }

    void ClearBonusObjects()
    {
        foreach (GameObject obj in bonusObjects.Values)
        {
            if (obj != null)
                Destroy(obj);
        }
        bonusObjects.Clear();
    }

    void UpdatePlayersText(PongSnapshot snapshot)
    {
        if (snapshot.Players.Count == 0)
        {
            playersText.text = "Players\n-";
            return;
        }

        string text = "Players\n";
        for (int i = 0; i < snapshot.Players.Count; i++)
        {
            PongPlayerInfo player = snapshot.Players[i];
            string arrow = player.Direction > 0 ? "+" : player.Direction < 0 ? "-" : ".";
            text += "#" + player.Id + " " + MMPongProtocol.ToSideCode(player.Side) + " " + player.Name + " " + arrow + "\n";
        }

        if (snapshot.Bonuses.Count > 0)
            text += "Bonus: " + snapshot.Bonuses.Count;

        playersText.text = text;
    }

    void UpdatePhasePanel(PongSnapshot snapshot)
    {
        if (phasePanel == null)
            return;

        if (!client.IsRunning && !server.IsRunning)
        {
            phasePanel.SetActive(false);
            return;
        }

        if (snapshot.Phase == PongGamePhase.Playing)
        {
            phasePanel.SetActive(false);
            return;
        }

        phasePanel.SetActive(true);
        if (snapshot.Phase == PongGamePhase.GameOver)
        {
            phaseTitleText.text = "Game Over";
            phaseBodyText.text =
                "Winner: " + snapshot.WinnerSide + "\n" +
                ScoreLine(snapshot) + "\n" +
                "Duration: " + FormatTime(snapshot.MatchSeconds) + "\n" +
                "Paddle hits: " + snapshot.PaddleHits + " | Bonuses: " + snapshot.BonusClaims;
            phaseButtonText.text = client.IsJoined ? "Restart" : "Waiting";
            phaseButton.interactable = client.IsJoined;
            if (phaseDisconnectButton != null)
                phaseDisconnectButton.gameObject.SetActive(true);
            return;
        }

        phaseTitleText.text = "Lobby";
        
        string playersList = "Connected Players (" + snapshot.Players.Count + "):\n";
        for (int i = 0; i < snapshot.Players.Count; i++)
        {
            PongPlayerInfo p = snapshot.Players[i];
            string sideName = p.Side == PongSide.None ? "Selecting..." : p.Side.ToString();
            playersList += "- " + p.Name + " (" + sideName + ")\n";
        }
        phaseBodyText.text = playersList + "\nTarget Score: " + MMPongSimulation.TargetScore;
        phaseBodyText.supportRichText = true;

        phaseButtonText.text = client.IsJoined ? "Start" : "Waiting";
        
        bool hasPickedSide = GetLocalSide() != PongSide.None;
        phaseButton.interactable = client.IsJoined && hasPickedSide;

        if (phaseDisconnectButton != null)
            phaseDisconnectButton.gameObject.SetActive(true);

        string[] sideNames = { "Left", "Right", "Top", "Bottom" };
        for (int i = 0; i < 4; i++)
        {
            PongSide side = (PongSide)i;
            
            PongPlayerInfo occupant = default;
            bool hasOccupant = false;
            for (int p = 0; p < snapshot.Players.Count; p++)
            {
                if (snapshot.Players[p].Side == side)
                {
                    occupant = snapshot.Players[p];
                    hasOccupant = true;
                    break;
                }
            }

            if (hasOccupant)
            {
                bool isSelf = occupant.Id == client.PlayerId;
                sideTexts[i].text = sideNames[i] + ": <b>" + occupant.Name + "</b>" + (isSelf ? " <color=#10b981>(You)</color>" : "");
                sideTexts[i].supportRichText = true;

                if (isSelf)
                {
                    sideButtons[i].gameObject.SetActive(true);
                    sideButtons[i].interactable = true;
                    sideButtons[i].GetComponentInChildren<Text>().text = "Leave";
                    StyleButton(sideButtons[i], new Color(0.8f, 0.25f, 0.25f, 1f));
                }
                else
                {
                    sideButtons[i].gameObject.SetActive(false);
                }
            }
            else
            {
                sideTexts[i].text = sideNames[i] + ": <color=#64748b>Empty</color>";
                sideTexts[i].supportRichText = true;
                
                sideButtons[i].gameObject.SetActive(true);
                sideButtons[i].interactable = client.IsJoined;
                sideButtons[i].GetComponentInChildren<Text>().text = "Claim";
                StyleButton(sideButtons[i], new Color(0.02f, 0.52f, 0.88f, 1f));
            }
        }
    }

    void UpdateScreenState(PongSnapshot snapshot)
    {
        bool connected = client.IsRunning || server.IsRunning;
        bool playing = connected && snapshot.Phase == PongGamePhase.Playing;
        bool showingPhaseScreen = connected && !playing;

        if (worldRoot != null)
            worldRoot.SetActive(playing);
        if (connectionPanel != null)
            connectionPanel.SetActive(!connected);
        if (scoreboardPanel != null)
            scoreboardPanel.SetActive(playing);
        if (playersText != null)
            playersText.gameObject.SetActive(playing);
        if (phasePanel != null)
            phasePanel.SetActive(showingPhaseScreen);

        bool showSideRows = showingPhaseScreen && (snapshot.Phase == PongGamePhase.Lobby);
        for (int i = 0; i < 4; i++)
        {
            if (sideTexts[i] != null && sideTexts[i].transform.parent != null)
            {
                sideTexts[i].transform.parent.gameObject.SetActive(showSideRows);
            }
        }
    }

    GameObject AttachToWorld(GameObject obj)
    {
        if (worldRoot != null)
            obj.transform.SetParent(worldRoot.transform, true);
        return obj;
    }

    static string ScoreLine(PongSnapshot snapshot)
    {
        return "L " + snapshot.LeftScore + " | R " + snapshot.RightScore + " | T " + snapshot.TopScore + " | B " + snapshot.BottomScore;
    }

    static string FormatTime(float seconds)
    {
        int whole = Mathf.Max(0, Mathf.RoundToInt(seconds));
        int minutes = whole / 60;
        int remainder = whole % 60;
        return minutes.ToString("00") + ":" + remainder.ToString("00");
    }

    void UpdateStatus(PongSide side, int direction, int claimBonusId)
    {
        string mode = server.IsRunning ? "Host + Client" : client.IsRunning ? "Client" : "Offline";
        if (autoplayEnabled)
            mode += " (BOT - B key to toggle)";
        else
            mode += " (B key for BOT)";
        string input = direction > 0 ? "+" : direction < 0 ? "-" : "idle";
        string controls = side == PongSide.Top || side == PongSide.Bottom
            ? "A/Q/Left and D/Right"
            : "Z/W/Up and S/Down";
        string claim = claimBonusId > 0 ? " | claiming bonus " + claimBonusId : "";
        SetStatus(mode + " | " + client.LastStatus + " | side: " + side + " | input: " + input + claim + " | controls: " + controls + " | Space claims bonus");
    }

    int ReadDirection(PongSide side)
    {
        if (autoplayEnabled && latestSnapshot != null)
        {
            float ballX = latestSnapshot.BallX;
            float ballY = latestSnapshot.BallY;
            float epsilon = 0.25f;

            if (side == PongSide.Top || side == PongSide.Bottom)
            {
                float paddleX = (side == PongSide.Top) ? latestSnapshot.TopPaddleX : latestSnapshot.BottomPaddleX;
                if (ballX > paddleX + epsilon)
                    return 1;
                if (ballX < paddleX - epsilon)
                    return -1;
                return 0;
            }
            else
            {
                float paddleY = (side == PongSide.Left) ? latestSnapshot.LeftPaddleY : latestSnapshot.RightPaddleY;
                if (ballY > paddleY + epsilon)
                    return 1;
                if (ballY < paddleY - epsilon)
                    return -1;
                return 0;
            }
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return 0;

        if (side == PongSide.Top || side == PongSide.Bottom)
        {
            bool left = IsPressed(keyboard.leftArrowKey) || IsPressed(keyboard.aKey) || IsPressed(keyboard.qKey);
            bool right = IsPressed(keyboard.rightArrowKey) || IsPressed(keyboard.dKey);
            if (left == right)
                return 0;
            return right ? 1 : -1;
        }

        bool up = IsPressed(keyboard.upArrowKey) || IsPressed(keyboard.wKey) || IsPressed(keyboard.zKey);
        bool down = IsPressed(keyboard.downArrowKey) || IsPressed(keyboard.sKey);
        if (up == down)
            return 0;
        return up ? 1 : -1;
    }

    int ReadClaimBonusId()
    {
        if (latestSnapshot == null || latestSnapshot.Bonuses.Count == 0)
            return NoClaim;

        if (autoplayEnabled)
        {
            return latestSnapshot.Bonuses[0].Id;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return NoClaim;

        if (!keyboard.spaceKey.wasPressedThisFrame && !keyboard.enterKey.wasPressedThisFrame)
            return NoClaim;

        return latestSnapshot.Bonuses[0].Id;
    }

    string ReadName()
    {
        return string.IsNullOrWhiteSpace(nameInput.text) ? "Player" : nameInput.text.Trim();
    }

    void UpdateScoreboard(PongSnapshot snapshot)
    {
        if (scoreboardPanel == null)
            return;

        int[] scores = {
            snapshot.LeftScore,
            snapshot.RightScore,
            snapshot.TopScore,
            snapshot.BottomScore
        };

        string[] sideNames = { "LEFT", "RIGHT", "TOP", "BOTTOM" };

        for (int i = 0; i < 4; i++)
        {
            PongSide side = (PongSide)i;
            
            string playerName = null;
            for (int p = 0; p < snapshot.Players.Count; p++)
            {
                if (snapshot.Players[p].Side == side)
                {
                    playerName = snapshot.Players[p].Name;
                    break;
                }
            }

            if (!string.IsNullOrEmpty(playerName))
            {
                if (playerName.Length > 7)
                    playerName = playerName.Substring(0, 7);
                scoreboardNameTexts[i].text = playerName;
            }
            else
            {
                scoreboardNameTexts[i].text = sideNames[i];
            }

            scoreboardScoreTexts[i].text = scores[i].ToString();
        }
    }

    void OnClaimButtonClicked(PongSide side)
    {
        if (!client.IsJoined)
            return;

        PongSide currentSide = GetLocalSide();
        if (currentSide == side)
        {
            client.RequestChooseSide(PongSide.None);
        }
        else
        {
            client.RequestChooseSide(side);
        }
    }

    PongSide GetLocalSide()
    {
        if (latestSnapshot != null && client.PlayerId > 0)
        {
            for (int i = 0; i < latestSnapshot.Players.Count; i++)
            {
                if (latestSnapshot.Players[i].Id == client.PlayerId)
                    return latestSnapshot.Players[i].Side;
            }
        }

        return PongSide.None;
    }

    int ReadPort()
    {
        if (!int.TryParse(portInput.text, out int port))
            port = DefaultPort;
        return Mathf.Clamp(port, 1024, 65535);
    }

    void SetStatus(string text)
    {
        if (statusText != null)
            statusText.text = text;
    }

    static bool IsPressed(KeyControl key)
    {
        return key != null && key.isPressed;
    }

    static GameObject CreateCube(string name, Vector3 position, Vector3 scale, Color color)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        obj.name = name;
        obj.transform.position = position;
        obj.transform.localScale = scale;
        ApplyColor(obj, color);
        return obj;
    }

    static GameObject CreateSphere(string name, Vector3 position, Vector3 scale, Color color)
    {
        GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        obj.name = name;
        obj.transform.position = position;
        obj.transform.localScale = scale;
        ApplyColor(obj, color);
        return obj;
    }

    static void ApplyColor(GameObject obj, Color color)
    {
        var renderer = obj.GetComponent<Renderer>();
        if (renderer != null)
            renderer.material.color = color;
    }

    static void EnsureEventSystem()
    {
        if (FindAnyObjectByType<EventSystem>() != null)
            return;

        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<InputSystemUIInputModule>();
    }

    static GameObject CreatePanel(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var borderImage = obj.AddComponent<Image>();
        borderImage.color = new Color(0.15f, 0.23f, 0.35f, 1f);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        var bgObj = new GameObject(name + " Background");
        bgObj.transform.SetParent(obj.transform, false);
        var bgImage = bgObj.AddComponent<Image>();
        bgImage.color = new Color(0.08f, 0.11f, 0.17f, 0.98f);
        RectTransform bgRect = bgObj.GetComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.pivot = new Vector2(0.5f, 0.5f);
        bgRect.anchoredPosition = Vector2.zero;
        bgRect.sizeDelta = new Vector2(-4f, -4f);
        
        return obj;
    }

    static Text CreateText(Transform parent, string name, Font font, int size, TextAnchor alignment, Vector2 anchor, Vector2 position, Vector2 rectSize)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        Text text = obj.AddComponent<Text>();
        text.text = name;
        text.font = font;
        text.fontSize = size;
        text.alignment = alignment;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = rectSize;
        return text;
    }

    static Text CreateLabel(Transform parent, string label, Font font, Vector2 position, int size)
    {
        return CreateText(parent, label, font, size, TextAnchor.UpperLeft, new Vector2(0f, 1f), position, new Vector2(240f, 24f));
    }

    static InputField CreateInput(Transform parent, Font font, string placeholder, Vector2 position, string defaultText)
    {
        var obj = new GameObject(placeholder + " Input");
        obj.transform.SetParent(parent, false);
        Image image = obj.AddComponent<Image>();
        image.color = new Color(0.12f, 0.16f, 0.23f, 1f);
        InputField input = obj.AddComponent<InputField>();
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = placeholder == "Port" ? new Vector2(72f, 28f) : new Vector2(166f, 28f);

        Text text = CreateText(obj.transform, "Text", font, 14, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(8f, 0f), new Vector2(rect.sizeDelta.x - 16f, 28f));
        text.color = Color.white;
        StretchText(text.rectTransform, new Vector2(8f, 0f), new Vector2(-8f, 0f));

        Text placeholderText = CreateText(obj.transform, "Placeholder", font, 14, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(8f, 0f), new Vector2(rect.sizeDelta.x - 16f, 28f));
        placeholderText.color = new Color(0.58f, 0.64f, 0.74f, 0.75f);
        placeholderText.text = placeholder;
        StretchText(placeholderText.rectTransform, new Vector2(8f, 0f), new Vector2(-8f, 0f));

        input.textComponent = text;
        input.placeholder = placeholderText;
        input.text = defaultText;
        return input;
    }

    static Toggle CreateToggle(Transform parent, Font font, string label, Vector2 position, bool isOn)
    {
        var obj = new GameObject(label + " Toggle");
        obj.transform.SetParent(parent, false);
        Toggle toggle = obj.AddComponent<Toggle>();
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(72f, 26f);

        var background = new GameObject("Background");
        background.transform.SetParent(obj.transform, false);
        Image backgroundImage = background.AddComponent<Image>();
        backgroundImage.color = new Color(0.85f, 0.88f, 0.94f, 1f);
        RectTransform bgRect = background.GetComponent<RectTransform>();
        bgRect.anchorMin = new Vector2(0f, 0.5f);
        bgRect.anchorMax = new Vector2(0f, 0.5f);
        bgRect.pivot = new Vector2(0f, 0.5f);
        bgRect.anchoredPosition = Vector2.zero;
        bgRect.sizeDelta = new Vector2(18f, 18f);

        var checkmark = new GameObject("Checkmark");
        checkmark.transform.SetParent(background.transform, false);
        Image checkImage = checkmark.AddComponent<Image>();
        checkImage.color = new Color(0.1f, 0.55f, 1f, 1f);
        RectTransform checkRect = checkmark.GetComponent<RectTransform>();
        checkRect.anchorMin = new Vector2(0.5f, 0.5f);
        checkRect.anchorMax = new Vector2(0.5f, 0.5f);
        checkRect.pivot = new Vector2(0.5f, 0.5f);
        checkRect.sizeDelta = new Vector2(10f, 10f);

        Text text = CreateText(obj.transform, label, font, 13, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(24f, 0f), new Vector2(60f, 26f));
        StretchText(text.rectTransform, new Vector2(24f, 0f), Vector2.zero);
        toggle.targetGraphic = backgroundImage;
        toggle.graphic = checkImage;
        toggle.isOn = isOn;
        return toggle;
    }

    static void StyleButton(Button button, Color baseColor)
    {
        if (button.targetGraphic != null)
        {
            button.targetGraphic.color = baseColor;
        }
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock cb = button.colors;
        cb.normalColor = baseColor;
        cb.highlightedColor = Color.Lerp(baseColor, Color.white, 0.15f);
        cb.pressedColor = Color.Lerp(baseColor, Color.black, 0.2f);
        cb.selectedColor = baseColor;
        cb.disabledColor = new Color(baseColor.r * 0.5f, baseColor.g * 0.5f, baseColor.b * 0.5f, 0.4f);
        button.colors = cb;
    }

    static Button CreateButton(Transform parent, Font font, string label, Vector2 position, UnityEngine.Events.UnityAction onClick)
    {
        var obj = new GameObject(label + " Button");
        obj.transform.SetParent(parent, false);
        Image image = obj.AddComponent<Image>();
        image.color = new Color(0.02f, 0.52f, 0.88f, 1f);
        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(onClick);
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(90f, 30f);

        StyleButton(button, new Color(0.02f, 0.52f, 0.88f, 1f));

        Text text = CreateText(obj.transform, label, font, 14, TextAnchor.MiddleCenter, new Vector2(0f, 0f), Vector2.zero, rect.sizeDelta);
        text.color = Color.white;
        StretchText(text.rectTransform, Vector2.zero, Vector2.zero);
        return button;
    }

    static void StretchText(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = Vector2.zero;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }
}
