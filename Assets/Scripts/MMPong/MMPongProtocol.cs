using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MMPong
{
    public enum PongSide
    {
        Left = 0,
        Right = 1,
        Top = 2,
        Bottom = 3,
        None = 4
    }

    public enum PongMessageType
    {
        Unknown,
        Join,
        Welcome,
        Input,
        Claim,
        Start,
        Restart,
        Snapshot,
        Ping,
        Pong,
        Leave,
        Error,
        ChooseSide
    }

    public enum PongGamePhase
    {
        Lobby = 0,
        Playing = 1,
        GameOver = 2
    }

    public struct PongPlayerInfo
    {
        public int Id;
        public PongSide Side;
        public string Name;
        public int Direction;
    }

    public struct PongBonusInfo
    {
        public int Id;
        public float X;
        public float Y;
    }

    public sealed class PongSnapshot
    {
        public int Tick;
        public float BallX;
        public float BallY;
        public float BallVelocityX;
        public float BallVelocityY;
        public float LeftPaddleY;
        public float RightPaddleY;
        public float TopPaddleX;
        public float BottomPaddleX;
        public int LeftScore;
        public int RightScore;
        public int TopScore;
        public int BottomScore;
        public PongGamePhase Phase;
        public PongSide WinnerSide;
        public float MatchSeconds;
        public int PaddleHits;
        public int BonusClaims;
        public readonly List<PongPlayerInfo> Players = new List<PongPlayerInfo>();
        public readonly List<PongBonusInfo> Bonuses = new List<PongBonusInfo>();
    }

    public sealed class PongMessage
    {
        public PongMessageType Type;
        public string Name;
        public PongSide Side;
        public int PlayerId;
        public int Sequence;
        public int Direction;
        public int BonusId;
        public int Tick;
        public string Error;
        public PongSnapshot Snapshot;
    }

    public static class MMPongProtocol
    {
        public const string Version = "MMPONG1";

        public static string Join(string playerName, PongSide side)
        {
            return string.Join("|", Version, "JOIN", EncodeText(playerName), ToSideCode(side));
        }

        public static string ChooseSide(int playerId, PongSide side)
        {
            return string.Join("|", Version, "CHOOSESIDE", playerId.ToString(CultureInfo.InvariantCulture), ToSideCode(side));
        }

        public static string Welcome(int playerId, PongSnapshot snapshot)
        {
            return string.Join("|", Version, "WELCOME", playerId.ToString(CultureInfo.InvariantCulture), SerializeSnapshotFields(snapshot));
        }

        public static string Input(int playerId, int sequence, int direction)
        {
            return string.Join("|", Version, "INPUT",
                playerId.ToString(CultureInfo.InvariantCulture),
                sequence.ToString(CultureInfo.InvariantCulture),
                ClampDirection(direction).ToString(CultureInfo.InvariantCulture));
        }

        public static string Claim(int playerId, int sequence, int bonusId)
        {
            return string.Join("|", Version, "CLAIM",
                playerId.ToString(CultureInfo.InvariantCulture),
                sequence.ToString(CultureInfo.InvariantCulture),
                bonusId.ToString(CultureInfo.InvariantCulture));
        }

        public static string Start(int playerId)
        {
            return string.Join("|", Version, "START", playerId.ToString(CultureInfo.InvariantCulture));
        }

        public static string Restart(int playerId)
        {
            return string.Join("|", Version, "RESTART", playerId.ToString(CultureInfo.InvariantCulture));
        }

        public static string Snapshot(PongSnapshot snapshot)
        {
            return string.Join("|", Version, "SNAPSHOT", SerializeSnapshotFields(snapshot));
        }

        public static string Leave(int playerId)
        {
            return string.Join("|", Version, "LEAVE", playerId.ToString(CultureInfo.InvariantCulture));
        }

        public static string Ping()
        {
            return string.Join("|", Version, "PING");
        }

        public static string Pong()
        {
            return string.Join("|", Version, "PONG");
        }

        public static string Error(string message)
        {
            return string.Join("|", Version, "ERROR", EncodeText(message));
        }

        public static bool TryParse(string raw, out PongMessage message)
        {
            message = null;
            if (string.IsNullOrWhiteSpace(raw))
                return false;

            string[] parts = raw.Trim().Split('|');
            if (parts.Length < 2 || parts[0] != Version)
                return false;

            message = new PongMessage();
            string kind = parts[1].ToUpperInvariant();

            try
            {
                switch (kind)
                {
                    case "JOIN":
                        if (parts.Length < 4)
                            return false;
                        message.Type = PongMessageType.Join;
                        message.Name = DecodeText(parts[2]);
                        message.Side = ParseSide(parts[3]);
                        return true;

                    case "WELCOME":
                        if (parts.Length < 23)
                            return false;
                        message.Type = PongMessageType.Welcome;
                        message.PlayerId = ParseInt(parts[2]);
                        message.Snapshot = ParseSnapshotFields(parts, 3);
                        message.Tick = message.Snapshot.Tick;
                        return true;

                    case "INPUT":
                        if (parts.Length < 5)
                            return false;
                        message.Type = PongMessageType.Input;
                        message.PlayerId = ParseInt(parts[2]);
                        message.Sequence = ParseInt(parts[3]);
                        message.Direction = ClampDirection(ParseInt(parts[4]));
                        return true;

                    case "CLAIM":
                        if (parts.Length < 5)
                            return false;
                        message.Type = PongMessageType.Claim;
                        message.PlayerId = ParseInt(parts[2]);
                        message.Sequence = ParseInt(parts[3]);
                        message.BonusId = ParseInt(parts[4]);
                        return true;

                    case "START":
                        if (parts.Length < 3)
                            return false;
                        message.Type = PongMessageType.Start;
                        message.PlayerId = ParseInt(parts[2]);
                        return true;

                    case "RESTART":
                        if (parts.Length < 3)
                            return false;
                        message.Type = PongMessageType.Restart;
                        message.PlayerId = ParseInt(parts[2]);
                        return true;

                    case "SNAPSHOT":
                        if (parts.Length < 22)
                            return false;
                        message.Type = PongMessageType.Snapshot;
                        message.Snapshot = ParseSnapshotFields(parts, 2);
                        message.Tick = message.Snapshot.Tick;
                        return true;

                    case "PING":
                        message.Type = PongMessageType.Ping;
                        return true;

                    case "PONG":
                        message.Type = PongMessageType.Pong;
                        return true;

                    case "LEAVE":
                        if (parts.Length < 3)
                            return false;
                        message.Type = PongMessageType.Leave;
                        message.PlayerId = ParseInt(parts[2]);
                        return true;

                    case "CHOOSESIDE":
                        if (parts.Length < 4)
                            return false;
                        message.Type = PongMessageType.ChooseSide;
                        message.PlayerId = ParseInt(parts[2]);
                        message.Side = ParseSide(parts[3]);
                        return true;

                    case "ERROR":
                        message.Type = PongMessageType.Error;
                        message.Error = parts.Length >= 3 ? DecodeText(parts[2]) : "Unknown error";
                        return true;
                }
            }
            catch
            {
                return false;
            }

            message.Type = PongMessageType.Unknown;
            return false;
        }

        public static string SerializeSnapshotFields(PongSnapshot snapshot)
        {
            return string.Join("|",
                snapshot.Tick.ToString(CultureInfo.InvariantCulture),
                F(snapshot.BallX),
                F(snapshot.BallY),
                F(snapshot.BallVelocityX),
                F(snapshot.BallVelocityY),
                F(snapshot.LeftPaddleY),
                F(snapshot.RightPaddleY),
                F(snapshot.TopPaddleX),
                F(snapshot.BottomPaddleX),
                snapshot.LeftScore.ToString(CultureInfo.InvariantCulture),
                snapshot.RightScore.ToString(CultureInfo.InvariantCulture),
                snapshot.TopScore.ToString(CultureInfo.InvariantCulture),
                snapshot.BottomScore.ToString(CultureInfo.InvariantCulture),
                ((int)snapshot.Phase).ToString(CultureInfo.InvariantCulture),
                ToSideCode(snapshot.WinnerSide),
                F(snapshot.MatchSeconds),
                snapshot.PaddleHits.ToString(CultureInfo.InvariantCulture),
                snapshot.BonusClaims.ToString(CultureInfo.InvariantCulture),
                SerializePlayers(snapshot.Players),
                SerializeBonuses(snapshot.Bonuses));
        }

        public static int ClampDirection(int direction)
        {
            if (direction > 0)
                return 1;
            if (direction < 0)
                return -1;
            return 0;
        }

        public static string ToSideCode(PongSide side)
        {
            switch (side)
            {
                case PongSide.Right:
                    return "R";
                case PongSide.Top:
                    return "T";
                case PongSide.Bottom:
                    return "B";
                case PongSide.Left:
                    return "L";
                default:
                    return "N";
            }
        }

        static PongSnapshot ParseSnapshotFields(string[] parts, int start)
        {
            var snapshot = new PongSnapshot
            {
                Tick = ParseInt(parts[start]),
                BallX = ParseFloat(parts[start + 1]),
                BallY = ParseFloat(parts[start + 2]),
                BallVelocityX = ParseFloat(parts[start + 3]),
                BallVelocityY = ParseFloat(parts[start + 4]),
                LeftPaddleY = ParseFloat(parts[start + 5]),
                RightPaddleY = ParseFloat(parts[start + 6]),
                TopPaddleX = ParseFloat(parts[start + 7]),
                BottomPaddleX = ParseFloat(parts[start + 8]),
                LeftScore = ParseInt(parts[start + 9]),
                RightScore = ParseInt(parts[start + 10]),
                TopScore = ParseInt(parts[start + 11]),
                BottomScore = ParseInt(parts[start + 12]),
                Phase = (PongGamePhase)ParseInt(parts[start + 13]),
                WinnerSide = ParseSide(parts[start + 14]),
                MatchSeconds = ParseFloat(parts[start + 15]),
                PaddleHits = ParseInt(parts[start + 16]),
                BonusClaims = ParseInt(parts[start + 17])
            };

            ParsePlayers(parts[start + 18], snapshot.Players);
            ParseBonuses(parts[start + 19], snapshot.Bonuses);
            return snapshot;
        }

        static string SerializePlayers(List<PongPlayerInfo> players)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < players.Count; i++)
            {
                if (i > 0)
                    builder.Append(';');

                PongPlayerInfo player = players[i];
                builder.Append(player.Id.ToString(CultureInfo.InvariantCulture));
                builder.Append(',');
                builder.Append(ToSideCode(player.Side));
                builder.Append(',');
                builder.Append(EncodeText(player.Name));
                builder.Append(',');
                builder.Append(ClampDirection(player.Direction).ToString(CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }

        static string SerializeBonuses(List<PongBonusInfo> bonuses)
        {
            var builder = new StringBuilder();
            for (int i = 0; i < bonuses.Count; i++)
            {
                if (i > 0)
                    builder.Append(';');

                PongBonusInfo bonus = bonuses[i];
                builder.Append(bonus.Id.ToString(CultureInfo.InvariantCulture));
                builder.Append(',');
                builder.Append(F(bonus.X));
                builder.Append(',');
                builder.Append(F(bonus.Y));
            }

            return builder.ToString();
        }

        static void ParsePlayers(string raw, List<PongPlayerInfo> players)
        {
            players.Clear();
            if (string.IsNullOrEmpty(raw))
                return;

            string[] items = raw.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                string[] fields = items[i].Split(',');
                if (fields.Length < 4)
                    continue;

                players.Add(new PongPlayerInfo
                {
                    Id = ParseInt(fields[0]),
                    Side = ParseSide(fields[1]),
                    Name = DecodeText(fields[2]),
                    Direction = ClampDirection(ParseInt(fields[3]))
                });
            }
        }

        static void ParseBonuses(string raw, List<PongBonusInfo> bonuses)
        {
            bonuses.Clear();
            if (string.IsNullOrEmpty(raw))
                return;

            string[] items = raw.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                string[] fields = items[i].Split(',');
                if (fields.Length < 3)
                    continue;

                bonuses.Add(new PongBonusInfo
                {
                    Id = ParseInt(fields[0]),
                    X = ParseFloat(fields[1]),
                    Y = ParseFloat(fields[2])
                });
            }
        }

        static string EncodeText(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                text = "Player";

            string trimmed = text.Trim();
            if (trimmed.Length > 20)
                trimmed = trimmed.Substring(0, 20);

            return Convert.ToBase64String(Encoding.UTF8.GetBytes(trimmed));
        }

        static string DecodeText(string encoded)
        {
            if (string.IsNullOrEmpty(encoded))
                return "Player";

            return Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        }

        static PongSide ParseSide(string raw)
        {
            if (raw.Equals("R", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Right", StringComparison.OrdinalIgnoreCase))
                return PongSide.Right;
            if (raw.Equals("T", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Top", StringComparison.OrdinalIgnoreCase))
                return PongSide.Top;
            if (raw.Equals("B", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Bottom", StringComparison.OrdinalIgnoreCase))
                return PongSide.Bottom;
            if (raw.Equals("L", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Left", StringComparison.OrdinalIgnoreCase))
                return PongSide.Left;
            return PongSide.None;
        }

        static string F(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        static int ParseInt(string value)
        {
            return int.Parse(value, CultureInfo.InvariantCulture);
        }

        static float ParseFloat(string value)
        {
            return float.Parse(value, CultureInfo.InvariantCulture);
        }
    }
}
