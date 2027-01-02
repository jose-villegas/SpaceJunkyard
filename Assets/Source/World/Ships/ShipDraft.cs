using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace SpaceJunkyard.World.Ships
{
    // A design on the workbench. It may be incomplete or too expensive, but it can always be saved.
    internal sealed class ShipDraft
    {
        internal const int MaxSteps = 64;

        private readonly ShipCatalog _catalog;
        // Each step as the ship was before it, whether another design took its place, whether it was on trial, and which design it was.
        private readonly List<(string Ship, bool Replaced, bool Trial, DesignHome Home)> _history = new();
        // Where Reset goes back to: a bare hull, or the ship as it arrived.
        private readonly string _start;
        // A new build was named on the bench, so Reset leaves that alone.
        private readonly bool _named;
        // Groups that no longer stand as copies do. They come apart with the end of the edit, if that came to anything.
        private readonly HashSet<int> _split = new();
        // The first part in hand when that was worked out, which holds for its whole way.
        private ShipLoad _splitFor;
        // Room for the places of all parts in hand.
        private Pose[] _placed = Array.Empty<Pose>();
        private bool _editing;
        private bool _recorded;
        private bool _changed;
        // Revision that the last comparison with the start was about.
        private int _compared;
        private ShipSpecs _plain;
        // The burn time of the last balance, which stays until the next is worked out. Zero if there was no
        // push, null for a design that never had a balance.
        private float? _balanced;

        internal ShipBlueprint Blueprint { get; private set; }
        internal DesignHome Home { get; private set; }
        // With the last balance. A design that never had one counts every engine at full.
        internal ShipSpecs Specs { get; private set; }
        internal bool Balanced => _balanced != null;
        // Goes up with every edit, so work done for an older design can be told apart.
        internal int Revision { get; private set; }
        internal bool CanUndo => _history.Count > 0;
        // Only here to try something out, so it must not quietly take the place of the player's own. Edits keep it on trial,
        // another design does not, and Undo brings this back along with the ship.
        internal bool Trial { get; set; }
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
        // Whether Reset would change anything. A new build goes back to its bare hull and keeps its name.
        internal bool CanReset => _named ? Blueprint.Parts.Count > 1 : Changed;
        internal bool Full => Blueprint.Parts.Count >= ShipBlueprint.MaxParts;

        internal ShipDraft(ShipCatalog catalog, string name) : this(catalog, Bare(catalog.Hull(), Fit(name)))
        {
            _named = true;
        }

        // Burn seconds are from an earlier balance of the same design, zero if there was none.
        internal ShipDraft(ShipCatalog catalog, ShipBlueprint start, float burnSeconds = 0)
        {
            _catalog = catalog;
            _balanced = burnSeconds > 0 ? burnSeconds : null;
            _start = JsonUtility.ToJson(start);
            Blueprint = start;
            Home = new DesignHome(start.Name);
            Derive();
        }

        internal void Balance(in ShipBalance balance)
        {
            _balanced = balance.BurnSeconds;
            Fit();
        }

        // Everything between Begin and End is undone in one step.
        internal void Begin()
        {
            End();
            _editing = true;
        }

        // False if it all came to nothing, so there is nothing to undo either.
        internal bool End()
        {
            var changed = _recorded && _history[^1].Ship != JsonUtility.ToJson(Blueprint);
            if (_recorded && !changed)
            {
                // For example, a part dragged out of the tray and put straight back.
                _history.RemoveAt(_history.Count - 1);
            }
            else if (changed)
            {
                Split();
            }
            KeepTogether();
            Trim();
            _editing = _recorded = false;
            return changed;
        }

        // Back to how it was at Begin, as if nothing had happened since.
        internal void Cancel()
        {
            if (_recorded)
            {
                var (ship, _, trial, _) = _history[^1];
                _history.RemoveAt(_history.Count - 1);
                Blueprint = JsonUtility.FromJson<ShipBlueprint>(ship);
                Trial = trial;
                Revision++;
                Derive();
            }
            KeepTogether();
            _editing = _recorded = false;
        }

        internal bool TryAdd(string id, Vector3 position, Quaternion? rotation = null)
        {
            return TryAdd(id, new[] { new Pose(position, rotation ?? Quaternion.identity) });
        }

        // One part, or several as copies of each other. All of them, or none if the ship has no room for so many.
        internal bool TryAdd(string id, IReadOnlyList<Pose> places)
        {
            if (Blueprint.Parts.Count + places.Count > ShipBlueprint.MaxParts || !_catalog.TryFind(id, out var module) || module.Root)
            {
                return false;
            }
            Record();
            var group = places.Count > 1 ? NewGroup() : 0;
            foreach (var place in places)
            {
                Blueprint.Parts.Add(new ShipPart
                {
                    Id = id, Position = Constrain(place.position), Rotation = place.rotation,
                    Join = module.HasJoin ? Blueprint.Join : ClayJoin.Soft, Group = group
                });
            }
            Derive();
            return true;
        }

        internal bool Place(int index, Vector3 position, Quaternion rotation)
        {
            return Place(new ShipLoad(Blueprint, index), position, rotation);
        }

        // False if the part is already there, within what anyone could see. Then nothing is recorded or checked. What it
        // carries goes along, and stops it at the edge of the build area: a turn that would lead past it does not happen.
        internal bool Place(ShipLoad load, Vector3 position, Quaternion rotation)
        {
            return Place(new[] { load }, new[] { new Pose(position, rotation) });
        }

        // The same for a part and its copies, each with what it carries. If one of them cannot turn, none moves.
        internal bool Place(ShipLoad[] loads, Pose[] poses)
        {
            if (_placed.Length != loads.Length)
            {
                _placed = new Pose[loads.Length];
            }
            var (moves, home) = (false, true);
            for (var i = 0; i < loads.Length; i++)
            {
                CheckMovable(loads[i].Part);
                var part = Blueprint.Parts[loads[i].Part];
                // Many small turns would otherwise drift off unit length and fail the save.
                var turn = math.normalize(poses[i].rotation);
                var turned = !ShipLoad.IsSame(turn, part.Rotation);
                // Not even the last digit changes for a part that only moves.
                turn = turned ? turn : part.Rotation;
                if (!loads[i].TryKeep(poses[i].position, turn, out var place) ||
                    turned && !ShipLoad.IsSame(place, Constrain(poses[i].position)))
                {
                    return false;
                }
                _placed[i] = new Pose(place, turn);
                moves |= turned || !ShipLoad.IsSame(place, part.Position);
                home &= ShipLoad.IsSame(place, (float3)loads[i].From.position) && ShipLoad.IsSame(turn, loads[i].From.rotation);
            }
            if (!moves)
            {
                return false;
            }
            Record();
            for (var i = 0; i < loads.Length; i++)
            {
                loads[i].Move(Blueprint, _placed[i].position, _placed[i].rotation);
            }
            if (home)
            {
                KeepTogether();
            }
            else if (_splitFor != loads[0])
            {
                KeepTogether();
                FindSplit(loads);
                _splitFor = loads[0];
            }
            if (!_editing)
            {
                Split();
            }
            return true;
        }

        // Without its copies, but with these parts that hang on it. The copies that are left keep their places around the ship, so
        // the ring has a gap. The last one is a part of its own.
        internal void Remove(int index, IEnumerable<int> carried = null)
        {
            CheckMovable(index);
            var gone = (carried ?? Array.Empty<int>()).Append(index).Distinct().OrderByDescending(part => part).ToArray();
            Record();
            foreach (var part in gone)
            {
                if (Blueprint.Parts[part].Group != 0)
                {
                    LeaveGap(part, gone);
                }
            }
            foreach (var part in gone)
            {
                Blueprint.Parts.RemoveAt(part);
            }
            Derive();
        }

        private void LeaveGap(int part, int[] gone)
        {
            var copies = Blueprint.Copies(part);
            var slots = Blueprint.Slots(copies, out var ring);
            for (var i = 0; i < slots.Length; i++)
            {
                (Blueprint.Parts[copies[i]].Ring, Blueprint.Parts[copies[i]].Slot) = (ring, slots[i]);
            }
            var left = copies.Except(gone).ToArray();
            if (left.Length == 1)
            {
                Blueprint.Parts[left[0]].Free();
            }
        }

        // Copies that met in the middle are one part from now on. Returns its place in the list.
        internal int Unite(int index)
        {
            CheckMovable(index);
            var copies = Blueprint.Copies(index);
            Record();
            Blueprint.Parts[index].Free();
            for (var i = copies.Count - 1; i >= 0; i--)
            {
                if (copies[i] != index)
                {
                    Blueprint.Parts.RemoveAt(copies[i]);
                    index -= copies[i] < index ? 1 : 0;
                }
            }
            Derive();
            return index;
        }

        // The part and these others are the copies from now on, in this order around the ship, and those that are gone are off it. One
        // step, and the part may have another place in the list then. False if the ship has no room for so many.
        internal bool TryCopy(ref int index, IReadOnlyCollection<ShipPart> others, ICollection<ShipPart> gone)
        {
            CheckMovable(index);
            var part = Blueprint.Parts[index];
            var rest = Blueprint.Parts.Where(each => !gone.Contains(each) && !others.Contains(each)).ToList();
            if (rest.Count + others.Count > ShipBlueprint.MaxParts)
            {
                return false;
            }
            Begin();
            Record();
            var lost = Enumerable.Range(0, Blueprint.Parts.Count).Where(i => gone.Contains(Blueprint.Parts[i])).ToArray();
            foreach (var each in lost)
            {
                if (Blueprint.Parts[each].Group != 0)
                {
                    LeaveGap(each, lost);
                }
            }
            var group = others.Count > 0 ? NewGroup() : 0;
            foreach (var copy in others.Append(part))
            {
                copy.Free();
                copy.Group = group;
            }
            rest.AddRange(others);
            Blueprint.Parts = rest;
            index = rest.IndexOf(part);
            Derive();
            End();
            return true;
        }

        // The copies stay where they are, each a part of its own.
        internal void Separate(int index)
        {
            var group = Blueprint.Parts[index].Group;
            if (group != 0)
            {
                Record();
                _split.Add(group);
                Split();
            }
        }

        // Null without a part, or for one that has no join.
        internal bool? IsSoft(int index)
        {
            if (index < 0)
            {
                return null;
            }
            var part = Blueprint.Parts[index];
            return _catalog.TryFind(part.Id, out var module) && module.HasJoin ? part.Join == ClayJoin.Soft : null;
        }

        // The choice is remembered for the parts still to come.
        internal void ToggleJoin(int index)
        {
            if (IsSoft(index) is not { } soft)
            {
                return;
            }
            Record();
            Blueprint.Join = soft ? ClayJoin.Hard : ClayJoin.Soft;
            foreach (var copy in Blueprint.Copies(index))
            {
                Blueprint.Parts[copy].Join = Blueprint.Join;
            }
        }

        // A numbered name from a save changes neither undo history nor the check in progress.
        internal void AcceptSavedName(string name)
        {
            Blueprint.Name = name;
            _compared = -1;
        }

        // From now on the bench is this design, with all steps since it became the one before.
        internal void Settle(DesignHome home)
        {
            for (var i = _history.Count - 1; i >= 0 && _history[i].Home == Home; i--)
            {
                var step = _history[i];
                step.Home = home;
                _history[i] = step;
            }
            Home = home;
        }

        // Keep the previous name when the field does not fit the save.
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

        internal void Load(ShipBlueprint blueprint, DesignHome home = null)
        {
            Begin();
            Record();
            _history[^1] = (_history[^1].Ship, true, Trial, Home);
            Blueprint = blueprint;
            Home = home ?? Home;
            Trial = false;
            _balanced = null;
            Derive();
            End();
        }

        // True if that brings back another design, not only an earlier step of this one.
        internal bool Undo()
        {
            End();
            if (!CanUndo)
            {
                return false;
            }
            var (ship, replaced, trial, home) = _history[^1];
            (Trial, Home) = (trial, home);
            Blueprint = JsonUtility.FromJson<ShipBlueprint>(ship);
            if (Home.Path != null)
            {
                // The name belongs to the file.
                Blueprint.Name = Home.Name;
            }
            _history.RemoveAt(_history.Count - 1);
            Revision++;
            _balanced = replaced ? null : _balanced;
            Derive();
            return replaced;
        }

        private void KeepTogether()
        {
            _split.Clear();
            _splitFor = null;
        }

        private int NewGroup()
        {
            return Blueprint.Parts.Max(part => part.Group) + 1;
        }

        // Copies that are carried along stay copies only if each part in hand carries one of them, or none where one is gone.
        private void FindSplit(IReadOnlyList<ShipLoad> loads)
        {
            Blueprint.Slots(Blueprint.Copies(loads[0].Part), out var ring);
            foreach (var load in loads)
            {
                for (var i = 1; i < load.Parts.Count; i++)
                {
                    var part = load.Parts[i];
                    var copies = Blueprint.Parts[part].Group != 0 ? Blueprint.Copies(part) : null;
                    if (copies == null)
                    {
                        continue;
                    }
                    Blueprint.Slots(copies, out var around);
                    if (around != ring || loads.Any(other => other.Parts.Count(copies.Contains) > 1) ||
                        loads.Sum(other => other.Parts.Count(copies.Contains)) != copies.Count)
                    {
                        _split.Add(Blueprint.Parts[part].Group);
                    }
                }
            }
        }

        private void Split()
        {
            foreach (var part in Blueprint.Parts)
            {
                if (_split.Contains(part.Group))
                {
                    part.Free();
                }
            }
            _split.Clear();
        }

        // What new parts start with changes nothing on the ship, nor do groups. Expects a copy that nobody else needs.
        private bool IsSameShip(ShipBlueprint other)
        {
            other.Join = Blueprint.Join;
            for (var i = 0; i < Math.Min(other.Parts.Count, Blueprint.Parts.Count); i++)
            {
                var part = Blueprint.Parts[i];
                (other.Parts[i].Group, other.Parts[i].Ring, other.Parts[i].Slot) = (part.Group, part.Ring, part.Slot);
            }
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
            _history.Add((JsonUtility.ToJson(Blueprint), false, Trial, Home));
            _recorded = _editing;
            if (!_editing)
            {
                Trim();
            }
        }

        // Only once a step is sure to stay, as a drag may still come to nothing.
        private void Trim()
        {
            if (_history.Count > MaxSteps)
            {
                _history.RemoveAt(0);
            }
        }

        private void Derive()
        {
            if (!Blueprint.TryDerive(_catalog, out var specs, out var error))
            {
                throw new InvalidOperationException(error);
            }
            _plain = specs;
            Fit();
        }

        private void Fit()
        {
            var specs = _plain;
            if (_balanced > 0)
            {
                specs.Balance(_balanced.Value);
            }
            else if (_balanced != null)
            {
                specs.Unbalance();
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

        private static string Fit(string name)
        {
            return DesignLibrary.Normalize(name, out var clean) == DesignFault.None ? clean : string.Empty;
        }

        private static ShipBlueprint Bare(string hull, string name)
        {
            return new ShipBlueprint
            {
                Version = ShipBlueprint.CurrentVersion,
                Name = name,
                Parts = { new ShipPart { Id = hull, Position = Vector3.zero, Rotation = Quaternion.identity } }
            };
        }
    }
}
