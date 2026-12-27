using UnityEngine;
using UnityEngine.InputSystem;

namespace BeatBrain
{
    [RequireComponent(typeof(Camera))]
    public sealed class PrototypeArena : MonoBehaviour
    {
        const int HalfWidth = 18;
        const int HalfHeight = 12;
        const float Speed = 6f;

        Camera view;
        Rigidbody2D player;
        Transform aim;
        Sprite pixel;
        Vector2 movement;

        void Awake()
        {
            view = GetComponent<Camera>();
            view.orthographic = true;
            view.orthographicSize = 6;
            pixel = Sprite.Create(Texture2D.whiteTexture,
                new Rect(0, 0, 1, 1), Vector2.one * .5f, 1, 0, SpriteMeshType.FullRect);

            BuildRoom();
            BuildPlayer();
            gameObject.AddComponent<SongClock>().Bind(view, player.transform);
        }

        void BuildRoom()
        {
            var room = new GameObject("Arena").transform;
            Box(room, "Floor", 0, 0, 36, 24, 0x101126, -5);
            for (int x = -16; x <= 16; x += 2)
                Box(room, "Grid", x, 0, .03f, 24, 0x21203E, -4);
            for (int y = -10; y <= 10; y += 2)
                Box(room, "Grid", 0, y, 36, .03f, 0x21203E, -4);

            for (int side = -1; side <= 1; side += 2)
            {
                Box(room, "Wall", side * (HalfWidth + .5f), 0, 1, 26, 0x583471, -2)
                    .gameObject.AddComponent<BoxCollider2D>();
                Box(room, "Wall", 0, side * (HalfHeight + .5f), 36, 1, 0x583471, -2)
                    .gameObject.AddComponent<BoxCollider2D>();
                Box(room, "Neon", side * HalfWidth, 0, .09f, 24, 0xFF488E, -1);
                Box(room, "Neon", 0, side * HalfHeight, 36, .09f, 0xFF488E, -1);
                for (int i = -3; i <= 3; i++)
                {
                    Box(room, "Mark", side * 2, i * .25f, .22f, .08f, 0x735796, -3);
                    Box(room, "Mark", i * .25f, side * 2, .08f, .22f, 0x735796, -3);
                }
            }
        }

        void BuildPlayer()
        {
            var hero = new GameObject("Player");
            player = hero.AddComponent<Rigidbody2D>();
            player.gravityScale = 0;
            player.constraints = RigidbodyConstraints2D.FreezeRotation;
            player.interpolation = RigidbodyInterpolation2D.Interpolate;
            hero.AddComponent<CircleCollider2D>().radius = .46f;

            Transform body = hero.transform;
            Box(body, "Jacket", 0, -.1f, .68f, .51f, 0x623BCD, 1);
            Box(body, "Hood", 0, .1f, .55f, .52f, 0xB49AFF, 2);
            Box(body, "Visor", 0, .07f, .44f, .23f, 0x161129, 3);
            Box(body, "Eyes", 0, .08f, .29f, .06f, 0x58FFF1, 4);
            foreach (int side in new[] { -1, 1 })
            {
                Box(body, "Headphone", side * .31f, .09f, .13f, .28f, 0xFF488E, 4);
                Box(body, "Boot", side * .17f, -.37f, .2f, .15f, 0x886AFF, 1);
            }
            aim = new GameObject("Aim").transform;
            aim.SetParent(body, false);
            Box(aim, "Barrel", .55f, 0, .52f, .14f, 0xD4FFFD, 5);
            Box(aim, "Tip", .82f, 0, .13f, .18f, 0x32F9EB, 6);
        }

        void Update()
        {
            var keys = Keyboard.current;
            movement = keys == null ? Vector2.zero : new Vector2(
                (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0)).normalized;
        }

        void FixedUpdate()
        {
            player.linearVelocity = movement * Speed;
        }

        void LateUpdate()
        {
            Vector3 position = player.transform.position;
            float limitX = Mathf.Max(0, HalfWidth + 1 - view.orthographicSize * view.aspect);
            float limitY = Mathf.Max(0, HalfHeight + 1 - view.orthographicSize);
            transform.position = new Vector3(Mathf.Clamp(position.x, -limitX, limitX),
                Mathf.Clamp(position.y, -limitY, limitY), -10);

            if (Mouse.current == null) return;
            Vector2 cursor = Mouse.current.position.ReadValue();
            Vector2 direction = view.ScreenToWorldPoint(new Vector3(cursor.x, cursor.y, 10)) - position;
            if (direction.sqrMagnitude > .0001f)
                aim.rotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        Transform Box(Transform parent, string label, float x, float y,
            float width, float height, int rgb, int order)
        {
            var part = new GameObject(label);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = new Vector3(x, y, 0);
            part.transform.localScale = new Vector3(width, height, 1);
            var renderer = part.AddComponent<SpriteRenderer>();
            renderer.sprite = pixel;
            renderer.color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
            renderer.sortingOrder = order;
            return part.transform;
        }

        void OnDestroy()
        {
            if (pixel != null) Destroy(pixel);
        }
    }
}
