using UnityEngine;

namespace CoachXuphir
{
    /// <summary>
    /// Membangun placeholder dari primitif Unity: ruangan kotak (pintu, kursi, meja, Draft Board,
    /// Wall of Legend), Coach kapsul biru, dan avatar kapsul abu-abu. Struktur hierarkinya sama dengan
    /// yang diharapkan prefab asli (RoomView + anchor, CoachViewBase, PlayerAvatarViewBase).
    /// Menu editor "Coach Xuphir/Buat Prefab Placeholder" menyimpan hasilnya sebagai prefab.
    /// </summary>
    public static class PlaceholderFactory
    {
        // Ukuran ruangan (meter). Kamera berada di sisi -Z, dinding belakang di +Z.
        private const float HalfWidth = 3f;
        private const float Back = 5f;
        private const float Front = -6f;
        private const float Height = 3.6f;
        private const float DoorZ = -0.5f;
        // Pintu lebar 1,4 m: lajur masuk (z -0,8) dan keluar (z -0,2) sama-sama muat.
        private const float DoorWidth = 1.4f;
        private const float DoorHeight = 2.2f;

        /// <summary>Tinggi permukaan dudukan kursi pemain (m); pinggul avatar (0,65 m) turun ke sini saat duduk.</summary>
        public const float PlayerSeatTop = 0.46f;
        public const float PlayerHipHeight = 0.65f;

        public static RoomView BuildRoom(Transform parent = null)
        {
            var root = new GameObject("Room (placeholder)").transform;
            root.SetParent(parent, false);
            var room = root.gameObject.AddComponent<RoomView>();

            var wall = Palette.Hex("#3A3F4C");
            var sideWall = Palette.Hex("#333847");
            var floor = Palette.Hex("#6B4E3A");
            var depth = Back - Front;
            var midZ = (Back + Front) / 2;

            var shell = new GameObject("Shell").transform;
            shell.SetParent(root, false);
            Mats.Primitive(PrimitiveType.Cube, "Floor", shell, new Vector3(0, -0.05f, midZ), new Vector3(HalfWidth * 2, 0.1f, depth), floor);
            Mats.Primitive(PrimitiveType.Cube, "BackWall", shell, new Vector3(0, Height / 2, Back + 0.05f), new Vector3(HalfWidth * 2 + 0.2f, Height, 0.1f), wall);
            Mats.Primitive(PrimitiveType.Cube, "LeftWall", shell, new Vector3(-HalfWidth - 0.05f, Height / 2, midZ), new Vector3(0.1f, Height, depth), sideWall);
            // Dinding kanan dengan lubang pintu.
            var doorA = DoorZ - DoorWidth / 2;
            var doorB = DoorZ + DoorWidth / 2;
            Mats.Primitive(PrimitiveType.Cube, "RightWall_Front", shell, new Vector3(HalfWidth + 0.05f, Height / 2, (Front + doorA) / 2), new Vector3(0.1f, Height, doorA - Front), sideWall);
            Mats.Primitive(PrimitiveType.Cube, "RightWall_Back", shell, new Vector3(HalfWidth + 0.05f, Height / 2, (doorB + Back) / 2), new Vector3(0.1f, Height, Back - doorB), sideWall);
            Mats.Primitive(PrimitiveType.Cube, "RightWall_Lintel", shell, new Vector3(HalfWidth + 0.05f, (DoorHeight + Height) / 2, DoorZ), new Vector3(0.1f, Height - DoorHeight, DoorWidth), sideWall);
            // Lantai luar pintu supaya avatar tidak melayang.
            Mats.Primitive(PrimitiveType.Cube, "Hallway", shell, new Vector3(HalfWidth + 1.2f, -0.06f, DoorZ), new Vector3(2.2f, 0.1f, 2f), floor * 0.7f);
            // Strip lampu di dinding belakang (warna ikut ambient lewat shader).
            Mats.Primitive(PrimitiveType.Cube, "LightStrip", shell, new Vector3(0, Height - 0.12f, Back - 0.02f), new Vector3(HalfWidth * 2, 0.05f, 0.04f), Color.white, Palette.AmbientNormal * 0.6f);

            // Pintu: engsel di sisi depan lubang, membuka ke dalam ruangan.
            var pivot = new GameObject("DoorPivot").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(HalfWidth, 0, doorA);
            Mats.Primitive(PrimitiveType.Cube, "Door", pivot, new Vector3(0, DoorHeight / 2, DoorWidth / 2), new Vector3(0.06f, DoorHeight, DoorWidth - 0.02f), Palette.Hex("#8C5A3C"));
            Mats.Primitive(PrimitiveType.Sphere, "Knob", pivot, new Vector3(-0.06f, 1.05f, DoorWidth - 0.15f), Vector3.one * 0.07f, Palette.Accent);
            room.doorPivot = pivot;
            // Lajur masuk (sisi depan pintu) dan lajur keluar (sisi belakang) terpisah 0,6 m.
            room.outsidePoint = Anchor(root, "OutsidePoint", new Vector3(HalfWidth + 1.3f, 0, DoorZ - 0.3f));
            room.insidePoint = Anchor(root, "InsidePoint", new Vector3(HalfWidth - 0.8f, 0, DoorZ - 0.3f));
            room.exitInsidePoint = Anchor(root, "ExitInsidePoint", new Vector3(HalfWidth - 0.55f, 0, DoorZ + 0.3f));
            room.exitOutsidePoint = Anchor(root, "ExitOutsidePoint", new Vector3(HalfWidth + 1.3f, 0, DoorZ + 0.3f));

            // Meja Coach, laptop, papan taktik 3 lane, kursi gaming.
            var coachPos = new Vector3(0, 0, 2.95f);
            var desk = new GameObject("Desk").transform;
            desk.SetParent(root, false);
            Mats.Primitive(PrimitiveType.Cube, "Top", desk, new Vector3(0, 0.78f, 2.35f), new Vector3(2.0f, 0.06f, 0.85f), Palette.Hex("#7A5638"));
            Mats.Primitive(PrimitiveType.Cube, "Front", desk, new Vector3(0, 0.4f, 1.96f), new Vector3(2.0f, 0.75f, 0.05f), Palette.Hex("#5A3E2B"));
            Mats.Primitive(PrimitiveType.Cube, "LegL", desk, new Vector3(-0.95f, 0.38f, 2.35f), new Vector3(0.06f, 0.76f, 0.8f), Palette.Hex("#5A3E2B"));
            Mats.Primitive(PrimitiveType.Cube, "LegR", desk, new Vector3(0.95f, 0.38f, 2.35f), new Vector3(0.06f, 0.76f, 0.8f), Palette.Hex("#5A3E2B"));
            var laptop = new GameObject("Laptop").transform;
            laptop.SetParent(desk, false);
            laptop.localPosition = new Vector3(0.55f, 0.82f, 2.45f);
            laptop.localRotation = Quaternion.Euler(0, 200, 0);
            Mats.Primitive(PrimitiveType.Cube, "Base", laptop, Vector3.zero, new Vector3(0.36f, 0.02f, 0.25f), Palette.Hex("#2B2E35"));
            var screen = Mats.Primitive(PrimitiveType.Cube, "Screen", laptop, new Vector3(0, 0.12f, 0.12f), new Vector3(0.36f, 0.24f, 0.015f), Palette.Hex("#1E2128"), Palette.Hex("#2D6CDF") * 0.5f);
            screen.transform.localRotation = Quaternion.Euler(-15, 0, 0);
            var tactic = new GameObject("TacticalBoard").transform;
            tactic.SetParent(desk, false);
            tactic.localPosition = new Vector3(-0.5f, 0.815f, 2.3f);
            Mats.Primitive(PrimitiveType.Cube, "Board", tactic, Vector3.zero, new Vector3(0.55f, 0.01f, 0.4f), Palette.Hex("#2E5E3A"));
            for (var i = 0; i < 3; i++)
                Mats.Primitive(PrimitiveType.Cube, "Lane" + i, tactic, new Vector3(0, 0.008f, -0.12f + i * 0.12f), new Vector3(0.5f, 0.004f, 0.03f), Palette.Hex("#D9D2B4"));
            var gaming = new GameObject("GamingChair").transform;
            gaming.SetParent(root, false);
            gaming.localPosition = coachPos + new Vector3(0, 0, 0.45f);
            Mats.Primitive(PrimitiveType.Cube, "Seat", gaming, new Vector3(0, 0.5f, 0), new Vector3(0.6f, 0.1f, 0.55f), Palette.Hex("#8B1E2D"));
            Mats.Primitive(PrimitiveType.Cube, "Back", gaming, new Vector3(0, 1.15f, 0.25f), new Vector3(0.62f, 1.2f, 0.1f), Palette.Hex("#8B1E2D"));
            Mats.Primitive(PrimitiveType.Cube, "Stripe", gaming, new Vector3(0, 1.15f, 0.19f), new Vector3(0.14f, 1.1f, 0.02f), Palette.Hex("#111111"));
            Mats.Primitive(PrimitiveType.Cylinder, "Post", gaming, new Vector3(0, 0.25f, 0), new Vector3(0.08f, 0.25f, 0.08f), Palette.Hex("#222222"));
            room.coachSpot = Anchor(root, "CoachSpot", coachPos, Quaternion.Euler(0, 180, 0));

            // Kursi pemain di depan meja, menghadap Coach.
            var seatPos = new[] { new Vector3(0.75f, 0, 1.25f), new Vector3(-0.75f, 0, 1.25f) };
            room.seats = new Transform[2];
            room.approachPoints = new Transform[2];
            for (var s = 0; s < 2; s++)
            {
                var facing = Quaternion.LookRotation(new Vector3(coachPos.x - seatPos[s].x, 0, coachPos.z - seatPos[s].z));
                room.seats[s] = Anchor(root, "Seat" + s, seatPos[s], facing);
                var chair = new GameObject("PlayerChair" + s).transform;
                chair.SetParent(root, false);
                chair.localPosition = seatPos[s];
                chair.localRotation = facing;
                Mats.Primitive(PrimitiveType.Cube, "Seat", chair, new Vector3(0, PlayerSeatTop - 0.04f, 0), new Vector3(0.5f, 0.08f, 0.5f), Palette.Hex("#4B5563"));
                Mats.Primitive(PrimitiveType.Cube, "Back", chair, new Vector3(0, 0.75f, -0.24f), new Vector3(0.5f, 0.6f, 0.06f), Palette.Hex("#4B5563"));
                Mats.Primitive(PrimitiveType.Cylinder, "Post", chair, new Vector3(0, 0.2f, 0), new Vector3(0.07f, 0.2f, 0.07f), Palette.Hex("#222222"));
            }
            room.approachPoints[0] = Anchor(root, "Approach0", new Vector3(1.6f, 0, 0.45f));
            room.approachPoints[1] = Anchor(root, "Approach1", new Vector3(0f, 0, 0.35f));
            // Jalur keluar: dari kursi ke sisi kanan ruangan (menjauhi lajur masuk), lalu ke lajur keluar pintu.
            room.exitApproachPoints = new[]
            {
                Anchor(root, "ExitApproach0", new Vector3(1.45f, 0, 0.85f)),
                Anchor(root, "ExitApproach1", new Vector3(-0.1f, 0, 0.75f)),
            };
            room.exitJoinPoint = Anchor(root, "ExitJoin", new Vector3(HalfWidth - 0.55f, 0, 0.75f));
            // Selebrasi: memutari meja Coach ke samping Draft Board (kanan untuk slot 0, kiri untuk slot 1).
            room.boardApproachPoints = new[]
            {
                Anchor(root, "BoardApproach0", new Vector3(1.5f, 0, 1.6f)),
                Anchor(root, "BoardApproach1", new Vector3(-1.5f, 0, 1.6f)),
            };
            room.boardSideSpots = new[]
            {
                Anchor(root, "BoardSide0", new Vector3(1.55f, 0, 4.0f), Quaternion.Euler(0, 200, 0)),
                Anchor(root, "BoardSide1", new Vector3(-1.55f, 0, 4.0f), Quaternion.Euler(0, 160, 0)),
            };

            // Kartu.
            room.cardAnchor = Anchor(root, "CardAnchor", new Vector3(0, 1.45f, 0.55f));
            room.cardSplitAnchors = new[]
            {
                Anchor(root, "CardSplit0", new Vector3(0.34f, 1.45f, 0.55f)),
                Anchor(root, "CardSplit1", new Vector3(-0.34f, 1.45f, 0.55f)),
            };
            room.cardResultAnchor = Anchor(root, "CardResultAnchor", new Vector3(-0.78f, 1.6f, 0.7f), Quaternion.Euler(0, -12, 0));

            // Draft Board di dinding belakang.
            var boardRoot = new GameObject("DraftBoard").transform;
            boardRoot.SetParent(root, false);
            boardRoot.localPosition = new Vector3(0, 2.6f, Back - 0.04f);
            Mats.Primitive(PrimitiveType.Cube, "Backing", boardRoot, Vector3.zero, new Vector3(1.75f, 1.3f, 0.05f), Palette.Hex("#1E2129"));
            var slots = new GameObject("Slots").transform;
            slots.SetParent(boardRoot, false);
            slots.localPosition = new Vector3(0, 0, -0.03f);
            var board = boardRoot.gameObject.AddComponent<DraftBoardView>();
            board.slotsRoot = slots;
            board.boardSize = new Vector2(1.6f, 1.15f);
            room.draftBoard = board;
            Sign(boardRoot, "Title", new Vector3(0, 0.8f, -0.03f), "DRAFT BOARD", 1.6f);
            room.standSpots = new[]
            {
                Anchor(root, "Stand0", new Vector3(1.45f, 0, 4.3f), Quaternion.Euler(0, 180, 0)),
                Anchor(root, "Stand1", new Vector3(2.0f, 0, 4.05f), Quaternion.Euler(0, 200, 0)),
                Anchor(root, "Stand2", new Vector3(2.5f, 0, 4.35f), Quaternion.Euler(0, 210, 0)),
            };

            // Wall of Legend di dinding kiri, menghadap tengah ruangan.
            var wallRoot = new GameObject("WallOfLegend").transform;
            wallRoot.SetParent(root, false);
            wallRoot.localPosition = new Vector3(-HalfWidth + 0.02f, 1.85f, 1.9f);
            wallRoot.localRotation = Quaternion.Euler(0, -90, 0);
            Mats.Primitive(PrimitiveType.Cube, "Backing", wallRoot, new Vector3(0, 0, 0.01f), new Vector3(2.55f, 2.85f, 0.02f), Palette.Hex("#15161B"));
            var frames = new GameObject("Frames").transform;
            frames.SetParent(wallRoot, false);
            var wol = wallRoot.gameObject.AddComponent<WallOfLegendView>();
            wol.framesRoot = frames;
            room.wallOfLegend = wol;
            Sign(wallRoot, "Title", new Vector3(0, 1.6f, -0.02f), "WALL OF LEGEND", 2.2f, Palette.TierAccent("legend"));

            // Shot kamera. Rotasi diatur menghadap targetnya; CameraDirector boleh menimpa arah hadap.
            room.shotWide = Shot(root, "Shot_Wide", new Vector3(0, 2.05f, -3.3f), new Vector3(0, 1.55f, 2.3f));
            room.shotDoor = Shot(root, "Shot_Door", new Vector3(-0.9f, 1.85f, -1.7f), new Vector3(HalfWidth, 1.0f, DoorZ));
            room.shotCoach = Shot(root, "Shot_Coach", new Vector3(0.05f, 1.5f, 1.35f), new Vector3(0, 1.3f, coachPos.z));
            room.shotWall = Shot(root, "Shot_Wall", new Vector3(-0.6f, 1.95f, 1.9f), wallRoot.position);
            return room;
        }

        public static CoachViewBase BuildCoach(Transform parent = null)
        {
            var root = new GameObject("Coach (placeholder)").transform;
            root.SetParent(parent, false);
            var view = root.gameObject.AddComponent<PlaceholderCoachView>();
            var blue = Palette.Hex("#2F6FED");
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            Mats.Primitive(PrimitiveType.Capsule, "Torso", body, new Vector3(0, 0.8f, 0), new Vector3(0.75f, 0.8f, 0.75f), blue);
            Mats.Primitive(PrimitiveType.Cylinder, "Cap", body, new Vector3(0, 1.58f, 0), new Vector3(0.6f, 0.05f, 0.6f), Palette.Hex("#1B2E5A"));
            Mats.Primitive(PrimitiveType.Cube, "Visor", body, new Vector3(0, 1.56f, 0.32f), new Vector3(0.4f, 0.03f, 0.22f), Palette.Hex("#1B2E5A"));
            Mats.Primitive(PrimitiveType.Cube, "Whistle", body, new Vector3(0.12f, 0.98f, 0.36f), new Vector3(0.07f, 0.05f, 0.08f), Palette.Accent);
            var eyeL = Mats.Primitive(PrimitiveType.Sphere, "EyeL", body, new Vector3(0.14f, 1.36f, 0.31f), Vector3.one * 0.13f, Color.white).transform;
            var eyeR = Mats.Primitive(PrimitiveType.Sphere, "EyeR", body, new Vector3(-0.14f, 1.36f, 0.31f), Vector3.one * 0.13f, Color.white).transform;
            Mats.Primitive(PrimitiveType.Sphere, "Pupil", eyeL, new Vector3(0, 0, 0.42f), Vector3.one * 0.45f, Palette.Ink);
            Mats.Primitive(PrimitiveType.Sphere, "Pupil", eyeR, new Vector3(0, 0, 0.42f), Vector3.one * 0.45f, Palette.Ink);
            var mouth = Mats.Primitive(PrimitiveType.Sphere, "Mouth", body, new Vector3(0, 1.16f, 0.345f), new Vector3(0.17f, 0.09f, 0.05f), Palette.Hex("#3A0F14")).transform;
            // Lengan: pivot di bahu, rotasi Z positif mengangkat lengan ke luar.
            var armL = Arm(body, "ArmLeft", new Vector3(0.4f, 1.1f, 0), blue);
            var armR = Arm(body, "ArmRight", new Vector3(-0.4f, 1.1f, 0), blue);
            var head = Anchor(root, "HeadAnchor", new Vector3(0, 1.35f, 0));
            view.body = body;
            view.mouth = mouth;
            view.armLeft = armL;
            view.armRight = armR;
            view.eyeLeft = eyeL;
            view.eyeRight = eyeR;
            view.SetHeadAnchor(head);
            return view;
        }

        public static PlayerAvatarViewBase BuildAvatar(Transform parent = null)
        {
            var root = new GameObject("PlayerAvatar (placeholder)").transform;
            root.SetParent(parent, false);
            var view = root.gameObject.AddComponent<PlaceholderAvatarView>();
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root, false);
            Mats.Primitive(PrimitiveType.Capsule, "Body", visual, new Vector3(0, 0.62f, 0), new Vector3(0.5f, 0.62f, 0.5f), Palette.Hex("#8A8F98"));
            var jersey = Mats.Primitive(PrimitiveType.Cylinder, "Jersey", visual, new Vector3(0, 0.58f, 0), new Vector3(0.53f, 0.2f, 0.53f), Palette.Role(null));
            Mats.Primitive(PrimitiveType.Sphere, "EyeL", visual, new Vector3(0.09f, 0.98f, 0.21f), Vector3.one * 0.08f, Color.white);
            Mats.Primitive(PrimitiveType.Sphere, "EyeR", visual, new Vector3(-0.09f, 0.98f, 0.21f), Vector3.one * 0.08f, Color.white);
            view.visual = visual;
            view.jersey = jersey.GetComponent<Renderer>();
            var tag = Anchor(root, "NametagAnchor", new Vector3(0, 1.62f, 0));
            view.SetNametagAnchor(tag);
            return view;
        }

        private static Transform Arm(Transform parent, string name, Vector3 shoulder, Color color)
        {
            var pivot = new GameObject(name).transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = shoulder;
            Mats.Primitive(PrimitiveType.Capsule, "Arm", pivot, new Vector3(0, -0.27f, 0), new Vector3(0.16f, 0.3f, 0.16f), color);
            Mats.Primitive(PrimitiveType.Sphere, "Hand", pivot, new Vector3(0, -0.55f, 0), Vector3.one * 0.17f, Palette.Hex("#F1C9A5"));
            return pivot;
        }

        private static Transform Anchor(Transform parent, string name, Vector3 localPos, Quaternion? rot = null)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            t.localRotation = rot ?? Quaternion.identity;
            return t;
        }

        private static Transform Shot(Transform parent, string name, Vector3 pos, Vector3 lookAt)
            => Anchor(parent, name, pos, Quaternion.LookRotation(lookAt - pos));

        private static void Sign(Transform parent, string name, Vector3 localPos, string text, float widthMeters, Color? color = null)
        {
            var canvas = Ui.WorldCanvas(parent, name, new Vector2(800, 110), widthMeters / 800f, 1);
            canvas.transform.localPosition = localPos;
            var label = Ui.Label(canvas.transform, "Text", 0, 0, 800, 110, text, 84, TextAnchor.MiddleCenter, color ?? Palette.TextMain, FontStyle.Bold);
            Ui.Outline(label);
        }
    }
}
