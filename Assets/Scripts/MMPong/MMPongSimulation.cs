using System.Collections.Generic;
using UnityEngine;

namespace MMPong
{
    public sealed class MMPongSimulation
    {
        public const float ArenaHalfWidth = 7.5f;
        public const float ArenaHalfHeight = 4.4f;
        public const float VerticalPaddleX = 6.8f;
        public const float HorizontalPaddleY = 3.95f;
        public const float VerticalPaddleHalfHeight = 0.85f;
        public const float HorizontalPaddleHalfWidth = 1.05f;
        public const float PaddleThickness = 0.22f;
        public const float BallRadius = 0.18f;
        public const float BonusRadius = 0.24f;
        public const float PaddleSpeedPerPlayer = 2.65f;
        public const float BallSpeed = 5.1f;
        public const int TargetScore = 5;

        const float BonusSpawnInterval = 5f;
        const int MaxBonuses = 3;

        readonly Dictionary<int, PlayerState> players = new Dictionary<int, PlayerState>();
        readonly List<BonusState> bonuses = new List<BonusState>();
        readonly System.Random random = new System.Random();

        int nextPlayerId = 1;
        int nextBonusId = 1;
        PongSide lastScoredSide = PongSide.Left;
        float bonusTimer = 1.5f;

        public int Tick { get; private set; }
        public float LeftPaddleY { get; private set; }
        public float RightPaddleY { get; private set; }
        public float TopPaddleX { get; private set; }
        public float BottomPaddleX { get; private set; }
        public Vector2 BallPosition { get; private set; }
        public Vector2 BallVelocity { get; private set; }
        public int LeftScore { get; private set; }
        public int RightScore { get; private set; }
        public int TopScore { get; private set; }
        public int BottomScore { get; private set; }
        public float MatchSeconds { get; private set; }
        public int PaddleHits { get; private set; }
        public int BonusClaims { get; private set; }
        public PongSide WinnerSide { get; private set; }
        public bool HasWinner { get; private set; }

        public MMPongSimulation()
        {
            ResetRound();
        }

        public void ResetMatch()
        {
            LeftScore = 0;
            RightScore = 0;
            TopScore = 0;
            BottomScore = 0;
            MatchSeconds = 0f;
            PaddleHits = 0;
            BonusClaims = 0;
            HasWinner = false;
            WinnerSide = PongSide.Left;
            bonuses.Clear();
            bonusTimer = 1.5f;
            ResetRound();
        }

        public int AddPlayer(string playerName, PongSide side)
        {
            int id = nextPlayerId++;
            players.Add(id, new PlayerState
            {
                Id = id,
                Name = string.IsNullOrWhiteSpace(playerName) ? "Player " + id : playerName.Trim(),
                Side = side,
                LastSequence = -1,
                LastClaimSequence = -1,
                Direction = 0,
                LastSeenAt = Time.realtimeSinceStartup
            });
            return id;
        }

        public bool HasPlayer(int playerId)
        {
            return players.ContainsKey(playerId);
        }

        public void TouchPlayer(int playerId)
        {
            if (players.TryGetValue(playerId, out PlayerState player))
                player.LastSeenAt = Time.realtimeSinceStartup;
        }

        public void RemovePlayer(int playerId)
        {
            players.Remove(playerId);
        }

        public bool IsSideOccupied(PongSide side, int excludingPlayerId = 0)
        {
            if (side == PongSide.None)
                return false;

            foreach (PlayerState player in players.Values)
            {
                if (player.Id != excludingPlayerId && player.Side == side)
                    return true;
            }
            return false;
        }

        public void ChangePlayerSide(int playerId, PongSide side)
        {
            if (players.TryGetValue(playerId, out PlayerState player))
            {
                player.Side = side;
            }
        }

        public bool SetInput(int playerId, int sequence, int direction)
        {
            if (!players.TryGetValue(playerId, out PlayerState player))
                return false;

            player.LastSeenAt = Time.realtimeSinceStartup;
            if (sequence <= player.LastSequence)
                return false;

            player.LastSequence = sequence;
            player.Direction = MMPongProtocol.ClampDirection(direction);
            return true;
        }

        public bool TryClaimBonus(int playerId, int sequence, int bonusId)
        {
            if (!players.TryGetValue(playerId, out PlayerState player))
                return false;

            player.LastSeenAt = Time.realtimeSinceStartup;
            if (sequence <= player.LastClaimSequence)
                return false;

            player.LastClaimSequence = sequence;

            for (int i = 0; i < bonuses.Count; i++)
            {
                if (bonuses[i].Id != bonusId)
                    continue;

                AwardPoint(player.Side);
                BonusClaims++;
                bonuses.RemoveAt(i);
                return true;
            }

            return false;
        }

        public int GetAggregatedInput(PongSide side)
        {
            int total = 0;
            foreach (PlayerState player in players.Values)
            {
                if (player.Side == side)
                    total += player.Direction;
            }
            return Mathf.Clamp(total, -4, 4);
        }

        public void RemoveInactivePlayers(float timeoutSeconds)
        {
            float now = Time.realtimeSinceStartup;
            var staleIds = new List<int>();

            foreach (PlayerState player in players.Values)
            {
                if (now - player.LastSeenAt > timeoutSeconds)
                    staleIds.Add(player.Id);
            }

            for (int i = 0; i < staleIds.Count; i++)
                players.Remove(staleIds[i]);
        }

        public int ForceSpawnBonus(Vector2 position)
        {
            int id = nextBonusId++;
            bonuses.Add(new BonusState { Id = id, Position = position });
            return id;
        }

        public void Step(float deltaTime)
        {
            Tick++;
            MatchSeconds += deltaTime;

            LeftPaddleY = ClampVerticalPaddle(LeftPaddleY + GetAggregatedInput(PongSide.Left) * PaddleSpeedPerPlayer * deltaTime);
            RightPaddleY = ClampVerticalPaddle(RightPaddleY + GetAggregatedInput(PongSide.Right) * PaddleSpeedPerPlayer * deltaTime);
            TopPaddleX = ClampHorizontalPaddle(TopPaddleX + GetAggregatedInput(PongSide.Top) * PaddleSpeedPerPlayer * deltaTime);
            BottomPaddleX = ClampHorizontalPaddle(BottomPaddleX + GetAggregatedInput(PongSide.Bottom) * PaddleSpeedPerPlayer * deltaTime);

            bonusTimer -= deltaTime;
            if (bonusTimer <= 0f)
            {
                bonusTimer = BonusSpawnInterval;
                if (bonuses.Count < MaxBonuses)
                    SpawnRandomBonus();
            }

            BallPosition += BallVelocity * deltaTime;

            ResolveVerticalPaddleCollision(PongSide.Left, -VerticalPaddleX, LeftPaddleY);
            ResolveVerticalPaddleCollision(PongSide.Right, VerticalPaddleX, RightPaddleY);
            ResolveHorizontalPaddleCollision(PongSide.Top, HorizontalPaddleY, TopPaddleX);
            ResolveHorizontalPaddleCollision(PongSide.Bottom, -HorizontalPaddleY, BottomPaddleX);
            ResolveBallBonusClaims();

            if (BallPosition.x < -ArenaHalfWidth)
            {
                AwardPoint(PongSide.Right);
                lastScoredSide = PongSide.Right;
                ResetRound();
            }
            else if (BallPosition.x > ArenaHalfWidth)
            {
                AwardPoint(PongSide.Left);
                lastScoredSide = PongSide.Left;
                ResetRound();
            }
            else if (BallPosition.y > ArenaHalfHeight)
            {
                AwardPoint(PongSide.Bottom);
                lastScoredSide = PongSide.Bottom;
                ResetRound();
            }
            else if (BallPosition.y < -ArenaHalfHeight)
            {
                AwardPoint(PongSide.Top);
                lastScoredSide = PongSide.Top;
                ResetRound();
            }
        }

        public PongSnapshot CreateSnapshot()
        {
            var snapshot = new PongSnapshot
            {
                Tick = Tick,
                BallX = BallPosition.x,
                BallY = BallPosition.y,
                BallVelocityX = BallVelocity.x,
                BallVelocityY = BallVelocity.y,
                LeftPaddleY = LeftPaddleY,
                RightPaddleY = RightPaddleY,
                TopPaddleX = TopPaddleX,
                BottomPaddleX = BottomPaddleX,
                LeftScore = LeftScore,
                RightScore = RightScore,
                TopScore = TopScore,
                BottomScore = BottomScore
            };

            foreach (PlayerState player in players.Values)
            {
                snapshot.Players.Add(new PongPlayerInfo
                {
                    Id = player.Id,
                    Side = player.Side,
                    Name = player.Name,
                    Direction = player.Direction
                });
            }

            for (int i = 0; i < bonuses.Count; i++)
            {
                snapshot.Bonuses.Add(new PongBonusInfo
                {
                    Id = bonuses[i].Id,
                    X = bonuses[i].Position.x,
                    Y = bonuses[i].Position.y
                });
            }

            snapshot.Players.Sort((a, b) => a.Id.CompareTo(b.Id));
            snapshot.Bonuses.Sort((a, b) => a.Id.CompareTo(b.Id));
            return snapshot;
        }

        void ResolveVerticalPaddleCollision(PongSide side, float paddleX, float paddleY)
        {
            bool movingTowardPaddle = side == PongSide.Left ? BallVelocity.x < 0f : BallVelocity.x > 0f;
            if (!movingTowardPaddle)
                return;

            float ballEdge = side == PongSide.Left ? BallPosition.x - BallRadius : BallPosition.x + BallRadius;
            bool reachedPaddle = side == PongSide.Left ? ballEdge <= paddleX : ballEdge >= paddleX;
            if (!reachedPaddle)
                return;

            if (Mathf.Abs(BallPosition.y - paddleY) > VerticalPaddleHalfHeight + BallRadius)
                return;

            float relativeHit = Mathf.Clamp((BallPosition.y - paddleY) / VerticalPaddleHalfHeight, -1f, 1f);
            float newX = side == PongSide.Left ? Mathf.Abs(BallVelocity.x) : -Mathf.Abs(BallVelocity.x);
            BallVelocity = new Vector2(newX, relativeHit * BallSpeed * 0.75f).normalized * BallSpeed;
            BallPosition = new Vector2(side == PongSide.Left ? paddleX + BallRadius : paddleX - BallRadius, BallPosition.y);
            PaddleHits++;
        }

        void ResolveHorizontalPaddleCollision(PongSide side, float paddleY, float paddleX)
        {
            bool movingTowardPaddle = side == PongSide.Top ? BallVelocity.y > 0f : BallVelocity.y < 0f;
            if (!movingTowardPaddle)
                return;

            float ballEdge = side == PongSide.Top ? BallPosition.y + BallRadius : BallPosition.y - BallRadius;
            bool reachedPaddle = side == PongSide.Top ? ballEdge >= paddleY : ballEdge <= paddleY;
            if (!reachedPaddle)
                return;

            if (Mathf.Abs(BallPosition.x - paddleX) > HorizontalPaddleHalfWidth + BallRadius)
                return;

            float relativeHit = Mathf.Clamp((BallPosition.x - paddleX) / HorizontalPaddleHalfWidth, -1f, 1f);
            float newY = side == PongSide.Top ? -Mathf.Abs(BallVelocity.y) : Mathf.Abs(BallVelocity.y);
            BallVelocity = new Vector2(relativeHit * BallSpeed * 0.75f, newY).normalized * BallSpeed;
            BallPosition = new Vector2(BallPosition.x, side == PongSide.Top ? paddleY - BallRadius : paddleY + BallRadius);
            PaddleHits++;
        }

        void ResolveBallBonusClaims()
        {
            for (int i = bonuses.Count - 1; i >= 0; i--)
            {
                if (Vector2.Distance(BallPosition, bonuses[i].Position) > BonusRadius + BallRadius)
                    continue;

                PongSide scorer = DominantBallSide();
                AwardPoint(scorer);
                BonusClaims++;
                bonuses.RemoveAt(i);
            }
        }

        void SpawnRandomBonus()
        {
            float x = RandomRange(-ArenaHalfWidth + 1.8f, ArenaHalfWidth - 1.8f);
            float y = RandomRange(-ArenaHalfHeight + 1.4f, ArenaHalfHeight - 1.4f);
            ForceSpawnBonus(new Vector2(x, y));
        }

        void ResetRound()
        {
            BallPosition = Vector2.zero;
            float angle;
            switch (lastScoredSide)
            {
                case PongSide.Right:
                    angle = RandomRange(145f, 215f);
                    break;
                case PongSide.Top:
                    angle = RandomRange(230f, 310f);
                    break;
                case PongSide.Bottom:
                    angle = RandomRange(50f, 130f);
                    break;
                default:
                    angle = RandomRange(-35f, 35f);
                    break;
            }

            float radians = angle * Mathf.Deg2Rad;
            BallVelocity = new Vector2(Mathf.Cos(radians), Mathf.Sin(radians)).normalized * BallSpeed;
        }

        void AwardPoint(PongSide side)
        {
            switch (side)
            {
                case PongSide.Right:
                    RightScore++;
                    break;
                case PongSide.Top:
                    TopScore++;
                    break;
                case PongSide.Bottom:
                    BottomScore++;
                    break;
                default:
                    LeftScore++;
                    break;
            }

            if (GetScore(side) >= TargetScore)
            {
                HasWinner = true;
                WinnerSide = side;
            }
        }

        int GetScore(PongSide side)
        {
            switch (side)
            {
                case PongSide.Right:
                    return RightScore;
                case PongSide.Top:
                    return TopScore;
                case PongSide.Bottom:
                    return BottomScore;
                default:
                    return LeftScore;
            }
        }

        PongSide DominantBallSide()
        {
            if (Mathf.Abs(BallVelocity.x) >= Mathf.Abs(BallVelocity.y))
                return BallVelocity.x >= 0f ? PongSide.Right : PongSide.Left;
            return BallVelocity.y >= 0f ? PongSide.Top : PongSide.Bottom;
        }

        float RandomRange(float min, float max)
        {
            return min + (float)random.NextDouble() * (max - min);
        }

        static float ClampVerticalPaddle(float y)
        {
            return Mathf.Clamp(y, -ArenaHalfHeight + VerticalPaddleHalfHeight, ArenaHalfHeight - VerticalPaddleHalfHeight);
        }

        static float ClampHorizontalPaddle(float x)
        {
            return Mathf.Clamp(x, -ArenaHalfWidth + HorizontalPaddleHalfWidth, ArenaHalfWidth - HorizontalPaddleHalfWidth);
        }

        sealed class PlayerState
        {
            public int Id;
            public string Name;
            public PongSide Side;
            public int LastSequence;
            public int LastClaimSequence;
            public int Direction;
            public float LastSeenAt;
        }

        sealed class BonusState
        {
            public int Id;
            public Vector2 Position;
        }
    }
}
