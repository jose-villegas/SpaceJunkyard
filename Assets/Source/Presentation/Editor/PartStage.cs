using System;
using System.Collections.Generic;
using System.Globalization;
using SpaceJunkyard.Presentation.Clay;
using SpaceJunkyard.Presentation.Models;
using SpaceJunkyard.Presentation.Yard;
using SpaceJunkyard.Presentation.Yard.Checks;
using SpaceJunkyard.World.Ships;
using TMPro;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace SpaceJunkyard.Presentation.Editor
{
    // Shows how a part stands: alone and on a bare hull, with its pivot, its ends and its axes drawn into the picture. For the
    // inspector and the sheet, so both show the same.
    internal sealed class PartStage : IDisposable
    {
        internal enum Spot
        {
            Side,
            Top,
            Tail
        }

        // The arrows of the yard are drawn in points. This makes one 0.9 long.
        private const float Scale = 0.008f;
        private const float DotRadius = 8;
        private const float RingRadius = 13;
        // Half a square, and where its letter stands from its middle.
        private const float Square = 0.75f;
        private const float Corner = 0.65f;
        // Room around what a picture shows.
        private const float Room = 1.08f;
        private const float LetterSize = 2;

        private static readonly Color Teal = new(0.42f, 0.96f, 0.86f);
        private static readonly Color Red = new(1, 0.4f, 0.33f);
        private static readonly Color Violet = new(0.74f, 0.58f, 1);
        private static readonly Color Yellow = new(1, 0.85f, 0.4f);

        private static PartStage _shared;

        private readonly ThumbnailStudio _studio;
        private readonly List<Object> _made = new();
        private readonly GameObject _marks;
        private readonly Transform _out;
        private readonly Transform _front;
        private readonly Transform[] _ends = new Transform[2];
        // Level with the ship's skin, between its two sides, and across.
        private readonly Transform[] _squares = new Transform[3];
        private readonly TextMeshPro[] _letters = new TextMeshPro[5];
        private readonly TextMeshPro _caption;
        // In front of everything. Its own, as the font's belongs to the project.
        private readonly Material _ink;
        private Shown _alone;
        private Shown _onShip;

        // One picture's part for as long as nothing about it changes, so turning it only takes a photograph.
        private struct Shown
        {
            internal string Key;
            internal ThumbnailSubject Subject;
            internal Pose Pose;
            internal string Words;
        }

        internal Transform Pivot { get; }
        internal IReadOnlyList<Transform> Ends => _ends;
        internal Vector3 Out => _out.up;
        internal Vector3 Front => _front.up;

        internal PartStage()
        {
            _studio = new ThumbnailStudio();
            try
            {
                _marks = new GameObject("Marks");
                _studio.Add(_marks);
                var clay = Keep(new Material(Shader.Find("SpaceJunkyard/Yard Handle")));
                var glass = Keep(Glass());
                var arrow = Keep(YardGizmo.Revolve("Part arrow", YardGizmo.ArrowOutline(), 24));
                var dot = Keep(YardGizmo.Revolve("Part pivot", YardGizmo.Arc(0, 0, DotRadius, -90, 90, 12), 24));
                var ring = Keep(YardGizmo.Revolve("Part end", YardGizmo.Arc(RingRadius, 0, 3, 0, 360, 8), 32));
                var square = Keep(BothSides());
                _ink = Keep(new Material(TMP_Settings.defaultFontAsset.material) { shader = Shader.Find("TextMeshPro/Distance Field Overlay") });
                Pivot = Mark("Pivot", dot, clay, "_Color", Color.white, Scale);
                _out = Mark("Out", arrow, clay, "_Color", Teal, Scale);
                _front = Mark("Front", arrow, clay, "_Color", Red, Scale);
                for (var i = 0; i < 2; i++)
                {
                    _ends[i] = Mark("End", ring, clay, "_Color", Yellow, Scale);
                }
                foreach (var (i, color) in new[] { (0, Teal), (1, Violet), (2, Yellow) })
                {
                    _squares[i] = Mark("Square", square, glass, "_BaseColor", new Color(color.r, color.g, color.b, 0.16f), Square);
                }
                foreach (var (i, letter, color) in new[] { (0, "L", Teal), (1, "M", Violet), (2, "C", Yellow), (3, "O", Teal), (4, "F", Red) })
                {
                    _letters[i] = Text(letter, LetterSize, new Vector2(1, 1), TextAlignmentOptions.Center);
                    _letters[i].color = color;
                    _letters[i].transform.SetParent(_marks.transform, false);
                }
                _caption = Text("", 1, new Vector2(10, 10), TextAlignmentOptions.TopLeft);
                _caption.gameObject.SetActive(false);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _alone.Subject?.Dispose();
            _onShip.Subject?.Dispose();
            _studio.Dispose();
            _made.ForEach(Object.DestroyImmediate);
        }

        // One for all inspectors until the scripts are loaded anew, as it opens the yard's scene for a moment. Null while it is
        // not there yet: no scene opens in the middle of drawing a window, so this calls back once it is.
        internal static PartStage Shared(Action ready)
        {
            if (_shared == null)
            {
                EditorApplication.delayCall += () => Open(ready);
            }
            return _shared;
        }

        private static void Open(Action ready)
        {
            if (_shared == null && !EditorApplication.isPlayingOrWillChangePlaymode)
            {
                _shared = new PartStage();
                AssemblyReloadEvents.beforeAssemblyReload += Close;
                EditorApplication.playModeStateChanged += CloseToPlay;
            }
            ready();
        }

        private static void CloseToPlay(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                Close();
            }
        }

        private static void Close()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= Close;
            EditorApplication.playModeStateChanged -= CloseToPlay;
            _shared?.Dispose();
            _shared = null;
        }

        // What the file says, one line for each field.
        internal static string[] Numbers(in PartStand stand)
        {
            var ends = !stand.Long ? "none" : stand.Ends.x == 0 ? Say(stand.Ends.y) : stand.Ends.y == 0 ? Say(stand.Ends.x)
                : $"{Say(stand.Ends.x)} and {Say(stand.Ends.y)}";
            return new[] { $"Pivot {Say(stand.Pivot)}", $"Ends {ends}", $"Out {Say(stand.Out)}", $"Front {Say(stand.Front)}" };
        }

        // The part by itself, turned this far from how the yard shows it. The version tells apart what a file held before.
        internal Texture2D Alone(string id, string version, Vector2 turned, int pixels, int supersampling = 2)
        {
            var part = PartThumbnailBake.Part(id);
            if (Renew(ref _alone, $"{id} {version}"))
            {
                _alone.Subject = _studio.Place(id);
                _alone.Pose = Pose.identity;
            }
            var stand = Stand(id);
            var reach = math.length(stand.Pivot) + YardGizmo.Tip * Scale + 0.2f;
            foreach (var axis in YardGizmo.Axes)
            {
                reach = math.max(reach, math.cmax(math.abs(ShipClay.Span(part, axis))));
            }
            return Photograph(_alone, stand, true, Vector3.zero, View(turned, false), 2 * Room * reach, pixels, supersampling);
        }

        // The part where the game would put it on a bare hull. The words say how deep it sits, or why it cannot.
        internal Texture2D OnShip(string id, string version, Spot spot, Vector2 turned, int pixels, out string words, int supersampling = 2)
        {
            var stand = Stand(id);
            if (Renew(ref _onShip, $"{id} {version} {spot}"))
            {
                var part = PartThumbnailBake.Part(id);
                _onShip.Words = Put(part, stand, spot);
                _onShip.Pose = new Pose(part.Position, part.Rotation);
                var ship = new ShipBlueprint();
                ship.Parts.Add(PartThumbnailBake.Part(ShipClay.Hull));
                ship.Parts.Add(part);
                _onShip.Subject = _studio.Place(part, ShipClay.Build(ship));
            }
            words = _onShip.Words;
            var middle = _onShip.Pose.position / 2;
            return Photograph(_onShip, stand, false, middle, View(turned, spot == Spot.Tail), 2 * Room * (ClayField.HullReach + middle.magnitude),
                pixels, supersampling);
        }

        // Words alone, from the upper left corner of a square ten units wide.
        internal Color[] Write(string words, int pixels, float size)
        {
            Only(null);
            _marks.SetActive(false);
            _caption.gameObject.SetActive(true);
            (_caption.text, _caption.fontSize) = (words, size);
            _caption.ForceMeshUpdate(true);
            // Letters are smooth by themselves, and this is the largest picture of the sheet.
            var colors = _studio.Take(Vector3.zero, Quaternion.identity, 10, pixels, 1);
            _caption.gameObject.SetActive(false);
            return colors;
        }

        private static PartStand Stand(string id)
        {
            return PartLibrary.TryFindStand(id, out var stand) ? stand : throw new ArgumentException($"{id} stands on nothing.", nameof(id));
        }

        private static string Put(ShipPart part, in PartStand stand, Spot spot)
        {
            var place = spot switch
            {
                // On the side that the yard shows, and on the open roof: in the crease before the fin a long part only leans.
                Spot.Side => new float3(0.3f, -0.14f, -3), Spot.Top => new float3(-0.8f, 3, -0.3f), _ => new float3(4, -0.14f, 0)
            };
            var footing = new Footing { Clay = new ClayField { Blend = ShipBlueprint.SoftBlend } };
            var stance = Stance.New(stand);
            var pose = footing.At(place, ref stance, stand);
            var piece = ShipClay.Alone(part).Value.Pieces[0];
            var fits = footing.TrySeat(piece, stance, stand, ref pose);
            // Past the build area no clay can be drawn, so there it shows at the edge.
            (part.Position, part.Rotation) = (math.clamp(pose.position, -ShipBlueprint.Reach, ShipBlueprint.Reach), pose.rotation);
            (piece.Center, piece.Rotation) = (pose.position, pose.rotation);
            var solid = new ShipSolid { Piece = piece };
            var work = new ContactWork();
            var depth = float.MinValue;
            // On top it sits in the deck.
            foreach (var other in new[] { ShipSolid.Hull, ShipSolid.Deck, ShipSolid.Fin })
            {
                depth = math.max(depth, Seat.Depth(solid, other, ref work));
            }
            var ship = new ClayField();
            ship.Pieces.Add(piece);
            var hidden = new SeatSearch(ship, default).Hidden(0, default, default).x;
            var sits = $"{Say(depth)} deep, {Say(math.round(100 * hidden))} % hidden";
            return fits ? sits : $"No place here: {Why(piece)}. {sits}";
        }

        private static string Why(in ClayPiece piece)
        {
            var ship = new ClayField();
            ship.Pieces.Add(piece);
            var moved = new PartSet();
            moved.Add(0);
            var bodies = new FixedList512Bytes<PartSet>();
            bodies.Add(moved);
            var check = Seat.Check(ship, default, bodies);
            return !check.Outside.IsEmpty ? "outside of the build area" : !check.TooDeep.IsEmpty ? "too deep"
                : !check.Apart.IsEmpty ? "it does not hold" : "its flame would burn into the ship";
        }

        private static bool Renew(ref Shown shown, string key)
        {
            if (shown.Key == key && shown.Subject != null)
            {
                return false;
            }
            shown.Subject?.Dispose();
            shown = new Shown { Key = key };
            return true;
        }

        // From where the yard looks, or from behind for what sits at the tail.
        private Quaternion View(Vector2 turned, bool tail)
        {
            var angles = _studio.Camera.transform.eulerAngles;
            var yaw = tail && _studio.Camera.transform.forward.x > 0 ? -angles.y : angles.y;
            return Quaternion.Euler(Mathf.Clamp(Mathf.DeltaAngle(0, angles.x) + turned.y, -89, 89), yaw + turned.x, 0);
        }

        private Texture2D Photograph(in Shown shown, in PartStand stand, bool squares, Vector3 middle, Quaternion view, float side, int pixels,
            int supersampling)
        {
            Only(shown.Subject);
            Lay(shown.Pose, stand, squares, view);
            var colors = _studio.Take(middle, view, side, pixels, supersampling);
            var picture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
            picture.SetPixels(Array.ConvertAll(colors, CutOut.Straight));
            picture.Apply();
            return picture;
        }

        private void Only(ThumbnailSubject subject)
        {
            foreach (var other in new[] { _alone.Subject, _onShip.Subject })
            {
                other?.Root.SetActive(other == subject);
            }
        }

        // Puts the marks where the numbers of the part say.
        private void Lay(Pose part, in PartStand stand, bool squares, Quaternion view)
        {
            _marks.SetActive(true);
            _marks.transform.SetPositionAndRotation(part.position, part.rotation);
            var (away, front, pivot) = ((Vector3)stand.Out, (Vector3)stand.Front, (Vector3)stand.Pivot);
            var side = Vector3.Cross(away, front);
            Pivot.localPosition = _out.localPosition = _front.localPosition = pivot;
            _out.localRotation = Quaternion.FromToRotation(Vector3.up, away);
            _front.localRotation = Quaternion.FromToRotation(Vector3.up, front);
            for (var i = 0; i < 2; i++)
            {
                _ends[i].gameObject.SetActive(stand.Ends[i] != 0);
                _ends[i].localPosition = stand.End(i);
                _ends[i].localRotation = Quaternion.FromToRotation(Vector3.up, Vector3.right);
            }
            foreach (var (i, normal, corner) in new[] { (0, away, front + side), (1, side, away - front), (2, front, away - side) })
            {
                _squares[i].gameObject.SetActive(squares);
                _squares[i].localPosition = pivot;
                _squares[i].localRotation = Quaternion.FromToRotation(Vector3.up, normal);
                _letters[i].gameObject.SetActive(squares);
                _letters[i].transform.localPosition = pivot + Corner * corner;
            }
            var past = YardGizmo.Tip * Scale + 0.12f;
            _letters[3].transform.localPosition = pivot + past * away;
            _letters[4].transform.localPosition = pivot + past * front;
            foreach (var letter in _letters)
            {
                letter.transform.rotation = view;
            }
        }

        private T Keep<T>(T item) where T : Object
        {
            item.hideFlags = HideFlags.DontSave;
            _made.Add(item);
            return item;
        }

        private Transform Mark(string name, Mesh mesh, Material material, string paint, Color color, float scale)
        {
            var mark = new GameObject(name);
            mark.transform.SetParent(_marks.transform, false);
            mark.transform.localScale = Vector3.one * scale;
            mark.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = mark.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var look = new MaterialPropertyBlock();
            look.SetColor(paint, color);
            renderer.SetPropertyBlock(look);
            return mark.transform;
        }

        private TextMeshPro Text(string words, float size, Vector2 room, TextAlignmentOptions alignment)
        {
            var item = new GameObject("Text", typeof(RectTransform));
            _studio.Add(item);
            // A text that wakes without a font writes into the material of the project's font, and Unity then saves that file.
            item.SetActive(false);
            var text = item.AddComponent<TextMeshPro>();
            text.fontSharedMaterial = _ink;
            text.font = TMP_Settings.defaultFontAsset;
            item.SetActive(true);
            text.rectTransform.sizeDelta = room;
            (text.text, text.fontSize, text.alignment) = (words, size, alignment);
            text.ForceMeshUpdate(true);
            return text;
        }

        // Unlit and see-through, as the inspector of the material would set it up.
        private static Material Glass()
        {
            var glass = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { renderQueue = (int)RenderQueue.Transparent };
            glass.SetFloat("_Surface", 1);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return glass;
        }

        // Two units wide and square to y, seen from above and below.
        private static Mesh BothSides()
        {
            var mesh = new Mesh
            {
                name = "Part square",
                vertices = new Vector3[] { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 2, 1, 0, 3, 2, 0 }
            };
            mesh.RecalculateBounds();
            return mesh;
        }

        private static string Say(float3 numbers)
        {
            return $"{Say(numbers.x)}, {Say(numbers.y)}, {Say(numbers.z)}";
        }

        private static string Say(float number)
        {
            return number.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
