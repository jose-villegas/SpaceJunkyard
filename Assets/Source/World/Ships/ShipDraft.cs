using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // A design on the workbench. It may be incomplete or too expensive, but it can always be saved.
    internal sealed class ShipDraft
    {
        internal const int MaxSteps = 64;
        private const string Hull = "hull.command";

        private readonly ShipCatalog _catalog;
        private readonly List<string> _history = new();
        // Where Reset goes back to: a bare hull, or the ship as it arrived.
        private readonly string _start;
        // A new build was named on the bench, so Reset leaves that alone.
        private readonly bool _named;
        private bool _editing;
        private bool _recorded;
        private bool _changed;
        // Revision that the last comparison with the start was about.
        private int _compared;

        internal ShipBlueprint Blueprint { get; private set; }
        internal ShipSpecs Specs { get; private set; }
        // Goes up with every edit, so work done for an older design can be told apart.
        internal int Revision { get; private set; }
        internal bool CanUndo => _history.Count > 0;
        internal bool Changed
        {
            get
            {
                if (_compared != Revision)
                {
                    _compared = Revision;
                    _changed = !IsSameShip(JsonUtility.FromJson<ShipBlueprint>(_start));
                }
                return _changed;
            }
        }
        internal bool Full => Blueprint.Parts.Count >= ShipBlueprint.MaxParts;

        internal ShipDraft(ShipCatalog catalog, string name) : this(catalog, Bare(Fit(name)))
        {
            _named = true;
        }

        internal ShipDraft(ShipCatalog catalog, ShipBlueprint start)
        {
            _catalog = catalog;
            _start = JsonUtility.ToJson(start);
            Blueprint = start;
            Derive();
        }

        // Everything between Begin and End is undone in one step.
        internal void Begin()
        {
            End();
            _editing = true;
        }

        internal void End()
        {
            if (_recorded && _history[^1] == JsonUtility.ToJson(Blueprint))
            {
                // For example, a part dragged out of the tray and put straight back.
                _history.RemoveAt(_history.Count - 1);
            }
            _editing = _recorded = false;
        }

        internal bool TryAdd(string id, Vector3 position)
        {
            if (Full || !_catalog.TryFind(id, out var module) || module.Root)
            {
                return false;
            }
            Record();
            Blueprint.Parts.Add(new ShipPart
            {
                Id = id, Position = Constrain(position), Rotation = Quaternion.identity,
                Join = module.HasJoin ? Blueprint.Join : ClayJoin.Soft
            });
            Derive();
            return true;
        }

        internal void Place(int index, Vector3 position, Quaternion rotation)
        {
            CheckMovable(index);
            Record();
            var part = Blueprint.Parts[index];
            part.Position = Constrain(position);
            // Many small turns would otherwise drift off unit length and fail the save.
            part.Rotation = math.normalize(rotation);
        }

        internal void Remove(int index)
        {
            CheckMovable(index);
            Record();
            Blueprint.Parts.RemoveAt(index);
            Derive();
        }

        // Null if the part has no join. Without a part, this is about the ones still to come.
        internal bool? IsSoft(int index)
        {
            if (index < 0)
            {
                return Blueprint.Join == ClayJoin.Soft;
            }
            var part = Blueprint.Parts[index];
            return _catalog.TryFind(part.Id, out var module) && module.HasJoin ? part.Join == ClayJoin.Soft : null;
        }

        internal void ToggleJoin(int index)
        {
            if (IsSoft(index) is not { } soft)
            {
                return;
            }
            Record();
            var join = soft ? ClayJoin.Hard : ClayJoin.Soft;
            if (index < 0)
            {
                Blueprint.Join = join;
            }
            else
            {
                Blueprint.Parts[index].Join = join;
            }
        }

        // Keeps the previous name if the new one is blank.
        internal void Rename(string name)
        {
            name = Fit(name);
            if (name.Length > 0 && name != Blueprint.Name)
            {
                Record();
                Blueprint.Name = name;
            }
        }

        internal void Reset()
        {
            var start = JsonUtility.FromJson<ShipBlueprint>(_start);
            start.Join = Blueprint.Join;
            if (_named)
            {
                start.Name = Blueprint.Name;
            }
            Load(start);
        }

        internal void Load(ShipBlueprint blueprint)
        {
            Begin();
            Record();
            Blueprint = blueprint;
            Derive();
            End();
        }

        // False if the ship itself stayed the same.
        internal bool Undo()
        {
            End();
            if (!CanUndo)
            {
                return false;
            }
            var last = Blueprint;
            Blueprint = JsonUtility.FromJson<ShipBlueprint>(_history[^1]);
            _history.RemoveAt(_history.Count - 1);
            Revision++;
            Derive();
            return !IsSameShip(last);
        }

        // What new parts start with changes nothing on the ship. Expects a copy that nobody else needs.
        private bool IsSameShip(ShipBlueprint other)
        {
            other.Join = Blueprint.Join;
            return JsonUtility.ToJson(Blueprint) == JsonUtility.ToJson(other);
        }

        // Comes before every edit.
        private void Record()
        {
            Revision++;
            if (_recorded)
            {
                return;
            }
            if (_history.Count == MaxSteps)
            {
                _history.RemoveAt(0);
            }
            _history.Add(JsonUtility.ToJson(Blueprint));
            _recorded = _editing;
        }

        private void Derive()
        {
            if (!Blueprint.TryDerive(_catalog, out var specs, out var error))
            {
                throw new InvalidOperationException(error);
            }
            Specs = specs;
        }

        private void CheckMovable(int index)
        {
            if (_catalog.TryFind(Blueprint.Parts[index].Id, out var module) && module.Root)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "The command hull stays in place.");
            }
        }

        private static Vector3 Constrain(Vector3 position)
        {
            return math.clamp(position, -ShipBlueprint.Reach, ShipBlueprint.Reach);
        }

        // The save counts UTF-8 bytes. Cut between characters, never through one.
        private static string Fit(string name)
        {
            name = (name ?? "").Trim();
            while (Encoding.UTF8.GetByteCount(name) > FixedString64Bytes.UTF8MaxLengthInBytes)
            {
                var last = name.Length - 1;
                name = name.Remove(last > 0 && char.IsLowSurrogate(name[last]) ? last - 1 : last);
            }
            return name.TrimEnd();
        }

        private static ShipBlueprint Bare(string name)
        {
            return new ShipBlueprint
            {
                Version = ShipBlueprint.CurrentVersion,
                Name = name,
                Parts = { new ShipPart { Id = Hull, Position = Vector3.zero, Rotation = Quaternion.identity } }
            };
        }
    }
}
