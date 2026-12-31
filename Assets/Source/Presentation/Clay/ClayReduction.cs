using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using SpaceJunkyard.World.Ships;
using Unity.Profiling;

namespace SpaceJunkyard.Presentation.Clay
{
    // Merges vertices of the Surface Nets mesh wherever the merged vertex stays within Error, as a root mean square, of
    // the planes around it. Flat and gently curved clay needs few triangles; creases, melts and paint borders keep
    // theirs. A vertex only ever moves onto a neighbour, so every vertex left keeps the normal and paint the field gave
    // it. Single threaded and in a fixed order, so the same field always gives the same mesh. A mesh still over its budget
    // of vertices then takes the cheapest of the costlier merges, until it fits. Compiled before its first run in the
    // editor too: without Burst it takes seconds.
    [BurstCompile(CompileSynchronously = true)]
    internal struct ClayReductionJob : IJob
    {
        private static readonly ProfilerMarker Marker = new("Clay.Reduce");
        internal ClayField Field;
        internal float Error;
        internal float Facing;
        internal int Budget;
        internal NativeList<float3> Vertices;
        internal NativeList<float3> Normals;
        internal NativeList<int> Owners;
        internal NativeList<float> Weights;
        internal NativeList<int> Indices;

        public void Execute()
        {
            using var timing = Marker.Auto();
            new ClayReduction
            {
                Error = Error, Facing = Facing, Budget = Budget, Vertices = Vertices, Normals = Normals, Owners = Owners,
                Weights = Weights, Indices = Indices
            }.Run(Field);
        }
    }

    // Its working memory lives only as long as one run.
    internal struct ClayReduction
    {
        // Below this, hull paint shows alone. Above Detail, only the piece's own paint. Matches WorkshopPaint.
        internal const float Plain = 0.34f;
        internal const float Detail = 0.66f;
        private const int Free = 0;
        private const int Seam = 1;
        private const int Locked = 2;
        // More neighbours than this stay where they are. Real ones have about six.
        private const int Crowd = 48;
        // Each round collapses about a tenth of what is left. Far more than any ship needs.
        private const int Passes = 256;
        // Over budget, the allowed error doubles each time no merge is left, up to this many times the error.
        private const float Widest = 32;
        // Bands round the edges of a hold show every corner of their outline, so merges there have to be three times as
        // close. Costs are squared.
        private const double Care = 9;

        internal float Error;
        // Least cosine between a new triangle and the field normal at each of its corners.
        internal float Facing;
        // Most vertices the mesh should end with, or 0 for no limit.
        internal int Budget;
        internal NativeList<float3> Vertices;
        internal NativeList<float3> Normals;
        internal NativeList<int> Owners;
        internal NativeList<float> Weights;
        internal NativeList<int> Indices;

        private NativeArray<int> _labels;
        private NativeArray<bool> _careful;
        // The farthest vertex each way stays, so the bounds stay those of the full surface.
        private NativeArray<bool> _pinned;
        private NativeArray<int> _kinds;
        private NativeArray<Quadric> _quadrics;
        private NativeArray<int> _starts;
        private NativeArray<int> _corners;
        // The last round that changed the triangles around each vertex, and the last one that collapsed it or onto it.
        private NativeArray<int> _touched;
        private NativeArray<int> _locked;
        // The best collapse of each vertex, kept until its neighbourhood changes.
        private NativeArray<Collapse> _best;
        private NativeList<Collapse> _candidates;
        private NativeArray<int> _filled;
        private int _pass;
        // Vertices still in use, and the most error a merge may cost this round, squared.
        private int _left;
        private double _limit;

        // The field is the clay the mesh was made of, whose pieces the owners are.
        internal void Run(in ClayField field)
        {
            var count = Vertices.Length;
            _labels = new NativeArray<int>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _careful = new NativeArray<bool>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _pinned = new NativeArray<bool>(count, Allocator.Temp);
            _kinds = new NativeArray<int>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _quadrics = new NativeArray<Quadric>(count, Allocator.Temp);
            _starts = new NativeArray<int>(count + 1, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _filled = new NativeArray<int>(count + 1, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _corners = new NativeArray<int>(Indices.Length, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _touched = new NativeArray<int>(count, Allocator.Temp);
            _locked = new NativeArray<int>(count, Allocator.Temp);
            _best = new NativeArray<Collapse>(count, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            _candidates = new NativeList<Collapse>(count, Allocator.Temp);
            Label(field);
            Pin();
            Connect();
            Measure();
            _left = count;
            _limit = (double)Error * Error;
            var last = Passes;
            for (_pass = 1; _pass <= last; _pass++)
            {
                Refresh();
                if (Shrink())
                {
                    Connect();
                    continue;
                }
                if (Budget <= 0 || _left <= Budget || _limit >= (double)Widest * Widest * Error * Error)
                {
                    break;
                }
                // Every vertex looks for its cheapest merge again, under the wider limit.
                _limit *= 4;
                last = _pass + Passes;
                for (var v = 0; v < _touched.Length; v++)
                {
                    _touched[v] = _pass;
                }
            }
            Compact();
        }

        // Pieces share hull paint, so only the paint a vertex shows tells borders apart. Blended paint sits MaxParts above a
        // piece's own, clear of every other piece's.
        private void Label(in ClayField field)
        {
            for (var v = 0; v < _labels.Length; v++)
            {
                var weight = Weights[v];
                _labels[v] = weight <= Plain ? 0 : 1 + Owners[v] + (weight < Detail ? ShipBlueprint.MaxParts : 0);
                _careful[v] = weight >= Detail && Owners[v] < field.Pieces.Length && field.Pieces[Owners[v]].OnBandedEdge(Vertices[v]);
            }
        }

        private void Pin()
        {
            var lowest = new int3(-1);
            var highest = new int3(-1);
            for (var v = 0; v < Vertices.Length; v++)
            {
                var p = Vertices[v];
                for (var axis = 0; axis < 3; axis++)
                {
                    lowest[axis] = lowest[axis] < 0 || p[axis] < Vertices[lowest[axis]][axis] ? v : lowest[axis];
                    highest[axis] = highest[axis] < 0 || p[axis] > Vertices[highest[axis]][axis] ? v : highest[axis];
                }
            }
            for (var axis = 0; axis < 3 && Vertices.Length > 0; axis++)
            {
                _pinned[lowest[axis]] = _pinned[highest[axis]] = true;
            }
        }

        // The triangles around each vertex, as corners: three times the triangle plus the corner.
        private void Connect()
        {
            for (var v = 0; v < _starts.Length; v++)
            {
                _starts[v] = 0;
                _filled[v] = 0;
            }
            for (var i = 0; i < Indices.Length; i++)
            {
                _starts[Indices[i] + 1]++;
            }
            for (var v = 1; v < _starts.Length; v++)
            {
                _starts[v] += _starts[v - 1];
            }
            for (var i = 0; i < Indices.Length; i++)
            {
                var v = Indices[i];
                _corners[_starts[v] + _filled[v]++] = i;
            }
        }

        // Only vertices whose triangles or neighbours changed in the last round can have a different best collapse.
        private void Refresh()
        {
            var ring = new FixedList512Bytes<int2>();
            for (var v = 0; v < _kinds.Length; v++)
            {
                if (_pass > 1 && _touched[v] != _pass - 1)
                {
                    continue;
                }
                _kinds[v] = _pinned[v] || _starts[v] == _starts[v + 1] || !Gather(v, ref ring) ? Locked : Kind(v, ring);
                var collapse = new Collapse { Cost = double.MaxValue, From = v, To = -1 };
                if (_kinds[v] != Locked)
                {
                    Cheapest(v, ring, out collapse.To, out collapse.Cost);
                }
                _best[v] = collapse;
            }
        }

        private readonly int Kind(int v, in FixedList512Bytes<int2> ring)
        {
            var other = -1;
            foreach (var neighbour in ring)
            {
                // Every edge of a closed surface borders two triangles.
                if (neighbour.y != 2)
                {
                    return Locked;
                }
                var label = _labels[neighbour.x];
                if (label == _labels[v])
                {
                    continue;
                }
                if (other >= 0 && other != label)
                {
                    return Locked;
                }
                other = label;
            }
            if (other < 0)
            {
                return Free;
            }
            // A border vertex may only slide along its border, which needs exactly one way in and one way out.
            var seams = 0;
            foreach (var neighbour in ring)
            {
                seams += IsSeam(v, neighbour.x) ? 1 : 0;
            }
            return seams == 2 ? Seam : Locked;
        }

        // Neighbours of a vertex and how many triangles each shares with it. False when there are too many.
        private readonly bool Gather(int v, ref FixedList512Bytes<int2> ring)
        {
            ring.Clear();
            for (var c = _starts[v]; c < _starts[v + 1]; c++)
            {
                var corner = _corners[c];
                var first = corner - corner % 3;
                for (var k = 0; k < 3 && Indices[first] >= 0; k++)
                {
                    var other = Indices[first + k];
                    if (other != v && !Count(ref ring, other))
                    {
                        if (ring.Length == Crowd)
                        {
                            return false;
                        }
                        ring.Add(new int2(other, 1));
                    }
                }
            }
            return true;
        }

        private static bool Count(ref FixedList512Bytes<int2> ring, int vertex)
        {
            for (var i = 0; i < ring.Length; i++)
            {
                if (ring[i].x == vertex)
                {
                    ring[i] += new int2(0, 1);
                    return true;
                }
            }
            return false;
        }

        // An edge inside one paint region where at least one of its triangles reaches into another.
        private readonly bool IsSeam(int v, int w)
        {
            var label = _labels[v];
            if (_labels[w] != label)
            {
                return false;
            }
            for (var c = _starts[v]; c < _starts[v + 1]; c++)
            {
                var first = _corners[c] - _corners[c] % 3;
                var third = Third(first, v, w);
                if (third >= 0 && _labels[third] != label)
                {
                    return true;
                }
            }
            return false;
        }

        // The corner of a triangle that is neither v nor w, or -1 if the triangle does not have both or is gone.
        private readonly int Third(int first, int v, int w)
        {
            var a = Indices[first];
            var b = Indices[first + 1];
            var c = Indices[first + 2];
            var hasW = a == w || b == w || c == w;
            if (!hasW || a < 0)
            {
                return -1;
            }
            return a != v && a != w ? a : b != v && b != w ? b : c;
        }

        // Each triangle's plane counts for its three corners, by area. Borders also hold a plane across them, so they
        // keep their line as well as the surface.
        private void Measure()
        {
            for (var first = 0; first < Indices.Length; first += 3)
            {
                var a = Vertices[Indices[first]];
                var b = Vertices[Indices[first + 1]];
                var c = Vertices[Indices[first + 2]];
                var normal = math.cross(b - a, c - a);
                var area = math.length(normal);
                if (area <= 0)
                {
                    continue;
                }
                normal /= area;
                var plane = Quadric.Plane(normal, a, 0.5 * area);
                for (var k = 0; k < 3; k++)
                {
                    _quadrics[Indices[first + k]] += plane;
                }
                for (var k = 0; k < 3; k++)
                {
                    Border(first, k, normal);
                }
            }
        }

        private void Border(int first, int k, float3 normal)
        {
            var v = Indices[first + k];
            var w = Indices[first + (k + 1) % 3];
            var third = Indices[first + (k + 2) % 3];
            if (_labels[v] != _labels[w] || _labels[third] == _labels[v])
            {
                return;
            }
            var a = Vertices[v];
            var edge = Vertices[w] - a;
            var across = math.normalizesafe(math.cross(edge, normal));
            var plane = Quadric.Plane(across, a, 2 * math.lengthsq(edge));
            _quadrics[v] += plane;
            _quadrics[w] += plane;
        }

        // One round of the cheapest collapses that do not touch each other. False when nothing more can go.
        private bool Shrink()
        {
            _candidates.Clear();
            var widened = _limit > (double)Error * Error;
            foreach (var best in _best)
            {
                if (best.To >= 0 && best.Cost <= _limit)
                {
                    _candidates.Add(best);
                }
            }
            _candidates.Sort();
            var ring = new FixedList512Bytes<int2>();
            var done = 0;
            foreach (var collapse in _candidates)
            {
                // Merges beyond the error only go as far as the budget needs.
                if (widened && _left <= Budget)
                {
                    break;
                }
                if (_locked[collapse.From] == _pass || _locked[collapse.To] == _pass)
                {
                    continue;
                }
                if (TryCollapse(collapse.From, collapse.To, ref ring))
                {
                    done++;
                    _left--;
                }
                else
                {
                    // It cannot happen until something around it changes.
                    _best[collapse.From] = new Collapse { Cost = double.MaxValue, From = collapse.From, To = -1 };
                }
            }
            if (done > 0)
            {
                Sweep();
            }
            return done > 0;
        }

        private readonly bool Cheapest(int v, in FixedList512Bytes<int2> ring, out int target, out double cost)
        {
            target = -1;
            cost = double.MaxValue;
            var seam = _kinds[v] == Seam;
            foreach (var neighbour in ring)
            {
                var w = neighbour.x;
                if (_labels[w] != _labels[v] || seam && !IsSeam(v, w))
                {
                    continue;
                }
                var sum = _quadrics[v] + _quadrics[w];
                var error = sum.Error(Vertices[w]) * (_careful[v] || _careful[w] ? Care : 1);
                if (error < cost)
                {
                    cost = error;
                    target = w;
                }
            }
            return target >= 0;
        }

        private bool TryCollapse(int v, int w, ref FixedList512Bytes<int2> ring)
        {
            if (!Gather(w, ref ring) || !Linked(v, ring) || !Keeps(v, w))
            {
                return false;
            }
            // Around w only those that aimed at it see a change: w only got more expensive.
            foreach (var neighbour in ring)
            {
                if (_best[neighbour.x].To == w)
                {
                    _touched[neighbour.x] = _pass;
                }
            }
            Gather(v, ref ring);
            Touch(ring);
            _touched[v] = _touched[w] = _pass;
            // The triangles of v now belong to w, but the list of w's triangles does not know yet. The others still
            // find theirs, rewritten in place.
            _locked[v] = _locked[w] = _pass;
            for (var c = _starts[v]; c < _starts[v + 1]; c++)
            {
                var corner = _corners[c];
                var first = corner - corner % 3;
                if (Indices[first] < 0)
                {
                    continue;
                }
                var dead = Third(first, v, w) >= 0;
                Indices[corner] = w;
                if (dead)
                {
                    Indices[first] = Indices[first + 1] = Indices[first + 2] = -1;
                }
            }
            _quadrics[w] += _quadrics[v];
            return true;
        }

        // Only the two triangles on the edge may share both ends. Anything more would pinch the surface.
        private readonly bool Linked(int v, in FixedList512Bytes<int2> around)
        {
            var shared = 0;
            for (var c = _starts[v]; c < _starts[v + 1]; c++)
            {
                var first = _corners[c] - _corners[c] % 3;
                for (var k = 0; k < 3 && Indices[first] >= 0; k++)
                {
                    var other = Indices[first + k];
                    shared += other != v && Holds(around, other) ? 1 : 0;
                }
            }
            // Each neighbour shows up in two of v's triangles, and only the two across the edge may be shared.
            return shared == 4;
        }

        private static bool Holds(in FixedList512Bytes<int2> ring, int vertex)
        {
            foreach (var neighbour in ring)
            {
                if (neighbour.x == vertex)
                {
                    return true;
                }
            }
            return false;
        }

        // No triangle may turn over or face away from the clay it stands for.
        private readonly bool Keeps(int v, int w)
        {
            for (var c = _starts[v]; c < _starts[v + 1]; c++)
            {
                var corner = _corners[c];
                var first = corner - corner % 3;
                if (Indices[first] < 0 || Third(first, v, w) >= 0)
                {
                    continue;
                }
                var a = Indices[first];
                var b = Indices[first + 1];
                var d = Indices[first + 2];
                var before = Face(a, b, d);
                a = a == v ? w : a;
                b = b == v ? w : b;
                d = d == v ? w : d;
                var after = Face(a, b, d);
                var length = math.length(after);
                if (length <= 1e-12f || math.dot(after, before) <= 0)
                {
                    return false;
                }
                after /= length;
                if (math.dot(after, Normals[a]) < Facing || math.dot(after, Normals[b]) < Facing ||
                    math.dot(after, Normals[d]) < Facing)
                {
                    return false;
                }
            }
            return true;
        }

        private readonly float3 Face(int a, int b, int c)
        {
            var corner = Vertices[a];
            return math.cross(Vertices[b] - corner, Vertices[c] - corner);
        }

        private void Touch(in FixedList512Bytes<int2> ring)
        {
            foreach (var neighbour in ring)
            {
                _touched[neighbour.x] = _pass;
            }
        }

        private void Sweep()
        {
            var kept = 0;
            for (var i = 0; i < Indices.Length; i += 3)
            {
                if (Indices[i] < 0)
                {
                    continue;
                }
                Indices[kept++] = Indices[i];
                Indices[kept++] = Indices[i + 1];
                Indices[kept++] = Indices[i + 2];
            }
            Indices.ResizeUninitialized(kept);
        }

        // Keeps the vertices that are still used, in their old order.
        private void Compact()
        {
            var places = new NativeArray<int>(Vertices.Length, Allocator.Temp);
            for (var i = 0; i < Indices.Length; i++)
            {
                places[Indices[i]] = 1;
            }
            var kept = 0;
            for (var v = 0; v < places.Length; v++)
            {
                if (places[v] == 0)
                {
                    continue;
                }
                places[v] = kept;
                Vertices[kept] = Vertices[v];
                Normals[kept] = Normals[v];
                Owners[kept] = Owners[v];
                Weights[kept] = Weights[v];
                kept++;
            }
            for (var i = 0; i < Indices.Length; i++)
            {
                Indices[i] = places[Indices[i]];
            }
            Vertices.ResizeUninitialized(kept);
            Normals.ResizeUninitialized(kept);
            Owners.ResizeUninitialized(kept);
            Weights.ResizeUninitialized(kept);
        }

        private struct Collapse : IComparable<Collapse>
        {
            public double Cost;
            public int From;
            public int To;

            // Each vertex offers one collapse, so this order has no ties.
            public readonly int CompareTo(Collapse other)
            {
                var order = Cost.CompareTo(other.Cost);
                return order != 0 ? order : From.CompareTo(other.From);
            }
        }

        // Sum of squared distances to planes, by weight. Doubles, because the terms cancel across the workspace.
        private struct Quadric
        {
            private double3 _a0;
            private double3 _a1;
            private double3 _a2;
            private double3 _b;
            private double _c;
            private double _weight;

            internal static Quadric Plane(float3 normal, float3 point, double weight)
            {
                var n = (double3)normal;
                var d = -math.dot(n, point);
                return new Quadric
                {
                    _a0 = weight * n.x * n, _a1 = weight * n.y * n, _a2 = weight * n.z * n, _b = weight * d * n,
                    _c = weight * d * d, _weight = weight
                };
            }

            public static Quadric operator +(Quadric x, Quadric y)
            {
                return new Quadric
                {
                    _a0 = x._a0 + y._a0, _a1 = x._a1 + y._a1, _a2 = x._a2 + y._a2, _b = x._b + y._b, _c = x._c + y._c,
                    _weight = x._weight + y._weight
                };
            }

            // Mean squared distance from the point to the planes.
            internal readonly double Error(float3 point)
            {
                var p = (double3)point;
                var ap = new double3(math.dot(_a0, p), math.dot(_a1, p), math.dot(_a2, p));
                var sum = math.dot(p, ap) + 2 * math.dot(_b, p) + _c;
                return math.max(sum, 0) / math.max(_weight, 1e-12);
            }
        }
    }
}
