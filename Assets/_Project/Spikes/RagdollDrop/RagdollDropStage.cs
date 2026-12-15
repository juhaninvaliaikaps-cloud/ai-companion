using System;
using System.Collections.Generic;
using UnityEngine;

namespace AICompanion.RagdollDrop
{
    /// <summary>
    /// Scratch scene only. Builds the doll when Play starts, lets the pointer lift one hand,
    /// and leaves her to the floor. Not an avatar mode, and it does not stand her up.
    /// </summary>
    public sealed class RagdollDropStage : MonoBehaviour
    {
        const float FloorTop = 0f;
        const string Hint = "Drag the hand on the right, then let go.";

        [Serializable]
        public struct PieceTexture
        {
            public string id;
            public Texture2D texture;
        }

        public PieceTexture[] textures;

        readonly List<Object> _owned = new List<Object>();
        Camera _camera;
        float _cameraDistance;
        Rigidbody2D _hand;
        TargetJoint2D _drag;
        RagdollGrab _grab;

        void Start()
        {
            _camera = Camera.main;
            if (_camera != null)
                _cameraDistance = -_camera.transform.position.z;

            _grab = new RagdollGrab();
            Build();
        }

        void Update()
        {
            if (_hand == null || _drag == null || _camera == null)
                return;

            Vector3 screen = Input.mousePosition;
            screen.z = _cameraDistance;
            Vector3 pointer = _camera.ScreenToWorldPoint(screen);
            Vector2 hand = _hand.position;
            if (_grab.TryBegin(Input.GetMouseButtonDown(0), pointer.x, pointer.y, hand.x, hand.y, RagdollCatalog.GrabRadius))
            {
                _drag.target = hand;
                _drag.enabled = true;
            }

            if (_grab.Holding)
                _drag.target = new Vector2(pointer.x, pointer.y);

            if (_grab.End(Input.GetMouseButtonUp(0)))
                _drag.enabled = false;
        }

        void FixedUpdate()
        {
            RagdollPhysicsStep step = RagdollPhysicsStepper.Plan(Physics2D.simulationMode, Time.fixedDeltaTime);
            if (!step.Run)
                return;

            Physics2D.Simulate(step.Seconds);
        }

        void OnDestroy()
        {
            for (int i = 0; i < _owned.Count; i++)
            {
                if (_owned[i] != null)
                    Destroy(_owned[i]);
            }
        }

        void OnGUI()
        {
            GUI.Label(new Rect(12f, 12f, 520f, 24f), Hint);
        }

        void Build()
        {
            RagdollPiece[] pieces = RagdollCatalog.Create();
            float lowest = RagdollLayout.LowestPointY(pieces, RagdollCatalog.TorsoPivotX, RagdollCatalog.TorsoPivotY);
            float torsoY = FloorTop + RagdollCatalog.DropClearance - lowest / RagdollCatalog.PixelsPerUnit;
            var bodies = new Rigidbody2D[pieces.Length];
            var colliders = new Collider2D[pieces.Length];
            var created = new bool[pieces.Length];
            int made = 0;
            int guard = 0;
            while (made < pieces.Length && guard < pieces.Length + 1)
            {
                guard++;
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (created[i])
                        continue;

                    RagdollPiece piece = pieces[i];
                    int parent = IndexOf(pieces, piece.ParentId);
                    if (piece.ParentId != null && parent < 0)
                    {
                        Debug.LogError("Ragdoll piece has no parent: " + piece.Id);
                        created[i] = true;
                        made++;
                        continue;
                    }

                    if (parent >= 0 && !created[parent])
                        continue;

                    Texture2D texture = TextureFor(piece.Id);
                    bodies[i] = CreatePiece(piece, texture, torsoY);
                    colliders[i] = bodies[i] != null ? bodies[i].GetComponent<Collider2D>() : null;
                    if (parent >= 0 && bodies[i] != null && bodies[parent] != null)
                        Join(bodies[i], bodies[parent], piece);

                    if (piece.Grabbable && bodies[i] != null)
                    {
                        _hand = bodies[i];
                        _drag = bodies[i].gameObject.AddComponent<TargetJoint2D>();
                        _drag.enabled = false;
                        _drag.autoConfigureTarget = false;
                        _drag.anchor = Vector2.zero;
                        _drag.maxForce = 1200f;
                        _drag.frequency = 6f;
                        _drag.dampingRatio = 0.9f;
                    }

                    created[i] = true;
                    made++;
                }
            }

            Physics2D.SyncTransforms();
            IgnoreRestOverlaps(colliders);
            CreateFloor();
        }

        static int IndexOf(RagdollPiece[] pieces, string id)
        {
            if (id == null)
                return -1;

            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Id == id)
                    return i;
            }

            return -1;
        }

        Texture2D TextureFor(string id)
        {
            if (textures == null)
                return null;

            for (int i = 0; i < textures.Length; i++)
            {
                if (textures[i].id == id)
                    return textures[i].texture;
            }

            return null;
        }

        Rigidbody2D CreatePiece(RagdollPiece piece, Texture2D texture, float torsoY)
        {
            if (texture == null || !texture.isReadable)
            {
                Debug.LogError("Ragdoll drop is missing a readable texture for " + piece.Id);
                return null;
            }

            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Clamp;
            var go = new GameObject(piece.Id);
            float ppu = RagdollCatalog.PixelsPerUnit;
            float x = (piece.PivotX - RagdollCatalog.TorsoPivotX) / ppu;
            float y = torsoY + (RagdollCatalog.TorsoPivotY - piece.PivotY) / ppu;
            go.transform.position = new Vector3(x, y, 0f);

            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(piece.PivotNx, piece.PivotNy),
                ppu,
                0,
                SpriteMeshType.FullRect);
            _owned.Add(renderer.sprite);
            renderer.sortingOrder = piece.SortingOrder;

            var body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Dynamic;
            body.mass = piece.Mass;
            body.linearDamping = 0.05f;
            body.angularDamping = piece.AngularDamping;
            body.gravityScale = 1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;

            if (!piece.Solid)
                return body;

            var box = go.AddComponent<BoxCollider2D>();
            box.size = new Vector2((piece.ColMaxX - piece.ColMinX) / ppu, (piece.ColMaxY - piece.ColMinY) / ppu);
            box.offset = new Vector2(
                (piece.ColMinX + piece.ColMaxX) * 0.5f / ppu,
                (piece.ColMinY + piece.ColMaxY) * 0.5f / ppu);
            return body;
        }

        static void Join(Rigidbody2D child, Rigidbody2D parent, RagdollPiece childPiece)
        {
            var hinge = child.gameObject.AddComponent<HingeJoint2D>();
            hinge.connectedBody = parent;
            hinge.autoConfigureConnectedAnchor = false;
            hinge.anchor = Vector2.zero;
            hinge.connectedAnchor = child.transform.position - parent.transform.position;
            hinge.enableCollision = false;
            hinge.useLimits = true;
            hinge.limits = new JointAngleLimits2D
            {
                min = childPiece.MinDegrees,
                max = childPiece.MaxDegrees
            };
        }

        static void IgnoreRestOverlaps(Collider2D[] colliders)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] == null)
                    continue;

                for (int j = i + 1; j < colliders.Length; j++)
                {
                    if (colliders[j] == null)
                        continue;

                    if (colliders[i].bounds.Intersects(colliders[j].bounds))
                        Physics2D.IgnoreCollision(colliders[i], colliders[j], true);
                }
            }
        }

        void CreateFloor()
        {
            var floor = new GameObject("Floor");
            floor.transform.position = new Vector3(0f, FloorTop, 0f);
            var body = floor.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Static;
            var box = floor.AddComponent<BoxCollider2D>();
            box.size = new Vector2(18f, 1f);
            box.offset = new Vector2(0f, -0.5f);
            var material = new PhysicsMaterial2D("RagdollFloor");
            material.friction = 0.7f;
            material.bounciness = 0.02f;
            box.sharedMaterial = material;
            _owned.Add(material);

            const int width = 180;
            const int height = 4;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var pixels = new Color32[width * height];
            var color = new Color32(150, 132, 112, 255);
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = color;
            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Point;
            texture.Apply(false, false);
            var renderer = floor.AddComponent<SpriteRenderer>();
            renderer.sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, width, height),
                new Vector2(0.5f, 1f),
                10f);
            renderer.sortingOrder = -10;
            _owned.Add(texture);
            _owned.Add(renderer.sprite);
        }
    }
}
