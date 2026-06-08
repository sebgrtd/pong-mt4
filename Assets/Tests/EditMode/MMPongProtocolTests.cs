using MMPong;
using NUnit.Framework;

public sealed class MMPongProtocolTests
{
    [Test]
    public void JoinRoundTripsNameAndSide()
    {
        string raw = MMPongProtocol.Join("Alice", PongSide.Top);

        Assert.IsTrue(MMPongProtocol.TryParse(raw, out PongMessage message));
        Assert.AreEqual(PongMessageType.Join, message.Type);
        Assert.AreEqual("Alice", message.Name);
        Assert.AreEqual(PongSide.Top, message.Side);
    }

    [Test]
    public void SnapshotRoundTripsPlayersAndScore()
    {
        var snapshot = new PongSnapshot
        {
            Tick = 42,
            BallX = 1.25f,
            BallY = -2.5f,
            BallVelocityX = 5f,
            BallVelocityY = 0.5f,
            LeftPaddleY = 1f,
            RightPaddleY = -1f,
            TopPaddleX = 2f,
            BottomPaddleX = -2f,
            LeftScore = 3,
            RightScore = 2,
            TopScore = 1,
            BottomScore = 4,
            Phase = PongGamePhase.GameOver,
            WinnerSide = PongSide.Bottom,
            MatchSeconds = 73f,
            PaddleHits = 12,
            BonusClaims = 2
        };
        snapshot.Players.Add(new PongPlayerInfo { Id = 7, Name = "Bob", Side = PongSide.Left, Direction = 1 });
        snapshot.Bonuses.Add(new PongBonusInfo { Id = 12, X = 0.5f, Y = -0.75f });

        string raw = MMPongProtocol.Snapshot(snapshot);

        Assert.IsTrue(MMPongProtocol.TryParse(raw, out PongMessage message));
        Assert.AreEqual(PongMessageType.Snapshot, message.Type);
        Assert.AreEqual(42, message.Snapshot.Tick);
        Assert.AreEqual(3, message.Snapshot.LeftScore);
        Assert.AreEqual(2, message.Snapshot.RightScore);
        Assert.AreEqual(1, message.Snapshot.TopScore);
        Assert.AreEqual(4, message.Snapshot.BottomScore);
        Assert.AreEqual(PongGamePhase.GameOver, message.Snapshot.Phase);
        Assert.AreEqual(PongSide.Bottom, message.Snapshot.WinnerSide);
        Assert.AreEqual(73f, message.Snapshot.MatchSeconds);
        Assert.AreEqual(12, message.Snapshot.PaddleHits);
        Assert.AreEqual(2, message.Snapshot.BonusClaims);
        Assert.AreEqual(1, message.Snapshot.Players.Count);
        Assert.AreEqual("Bob", message.Snapshot.Players[0].Name);
        Assert.AreEqual(1, message.Snapshot.Bonuses.Count);
        Assert.AreEqual(12, message.Snapshot.Bonuses[0].Id);
    }

    [Test]
    public void SimulationAggregatesInputsPerSideAndIgnoresOldSequence()
    {
        var simulation = new MMPongSimulation();
        int a = simulation.AddPlayer("A", PongSide.Left);
        int b = simulation.AddPlayer("B", PongSide.Left);
        int c = simulation.AddPlayer("C", PongSide.Top);
        int d = simulation.AddPlayer("D", PongSide.Bottom);

        Assert.IsTrue(simulation.SetInput(a, 1, 1));
        Assert.IsTrue(simulation.SetInput(b, 1, 1));
        Assert.IsTrue(simulation.SetInput(c, 1, -1));
        Assert.IsTrue(simulation.SetInput(d, 1, 1));
        Assert.IsFalse(simulation.SetInput(a, 1, -1));

        Assert.AreEqual(2, simulation.GetAggregatedInput(PongSide.Left));
        Assert.AreEqual(-1, simulation.GetAggregatedInput(PongSide.Top));
        Assert.AreEqual(1, simulation.GetAggregatedInput(PongSide.Bottom));
    }

    [Test]
    public void BonusClaimIsFirstWriterWins()
    {
        var simulation = new MMPongSimulation();
        int left = simulation.AddPlayer("Left", PongSide.Left);
        int right = simulation.AddPlayer("Right", PongSide.Right);
        int bonusId = simulation.ForceSpawnBonus(UnityEngine.Vector2.zero);

        Assert.IsTrue(simulation.TryClaimBonus(left, 1, bonusId));
        Assert.IsFalse(simulation.TryClaimBonus(right, 1, bonusId));

        PongSnapshot snapshot = simulation.CreateSnapshot();
        Assert.AreEqual(1, snapshot.LeftScore);
        Assert.AreEqual(0, snapshot.RightScore);
        Assert.AreEqual(0, snapshot.Bonuses.Count);
    }

    [Test]
    public void ClaimPacketRoundTripsBonusId()
    {
        string raw = MMPongProtocol.Claim(3, 44, 99);

        Assert.IsTrue(MMPongProtocol.TryParse(raw, out PongMessage message));
        Assert.AreEqual(PongMessageType.Claim, message.Type);
        Assert.AreEqual(3, message.PlayerId);
        Assert.AreEqual(44, message.Sequence);
        Assert.AreEqual(99, message.BonusId);
    }

    [Test]
    public void StartAndRestartPacketsRoundTrip()
    {
        Assert.IsTrue(MMPongProtocol.TryParse(MMPongProtocol.Start(5), out PongMessage start));
        Assert.AreEqual(PongMessageType.Start, start.Type);
        Assert.AreEqual(5, start.PlayerId);

        Assert.IsTrue(MMPongProtocol.TryParse(MMPongProtocol.Restart(6), out PongMessage restart));
        Assert.AreEqual(PongMessageType.Restart, restart.Type);
        Assert.AreEqual(6, restart.PlayerId);
    }
}
