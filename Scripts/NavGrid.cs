using Godot;
using System.Collections.Generic;

namespace Cybin;

// Walkability grid for ground vehicles. A cell is blocked when a tree or rock, widened by a typical
// vehicle's half-width, covers its centre, or when it lies outside the playable area. Paths are found
// with A* over the grid and then straightened, so vehicles only turn at the corners of obstacles.
public sealed class NavGrid
{
	public const float Cell = 1.5f, Clearance = 1.2f;
	private const int MaxExpansions = 120000, SearchRadius = 8;
	private readonly int _size;
	private readonly float _half;
	private readonly bool[] _blocked;
	// Reused between searches: a cell's values are valid only when its stamp is the current search's.
	private readonly float[] _cost;
	private readonly int[] _from, _stamp;
	private readonly bool[] _closed;
	private int _search;
	private readonly PriorityQueue<int, float> _open = new();

	public NavGrid(float mapSize, float limit, IEnumerable<Battlefield.Obstacle> obstacles)
	{
		_half = mapSize / 2;
		_size = Mathf.CeilToInt(mapSize / Cell);
		int cells = _size * _size;
		_blocked = new bool[cells]; _cost = new float[cells]; _from = new int[cells]; _stamp = new int[cells]; _closed = new bool[cells];
		for (int z = 0; z < _size; z++)
			for (int x = 0; x < _size; x++)
			{
				var centre = ToWorld(x, z);
				_blocked[z * _size + x] = Mathf.Abs(centre.X) > limit || Mathf.Abs(centre.Z) > limit;
			}
		foreach (var obstacle in obstacles)
		{
			float reach = obstacle.Radius + Clearance;
			var from = ToCell(obstacle.Center - new Vector3(reach, 0, reach));
			var to = ToCell(obstacle.Center + new Vector3(reach, 0, reach));
			for (int z = from.Y; z <= to.Y; z++)
				for (int x = from.X; x <= to.X; x++)
					if (ToWorld(x, z).DistanceTo(obstacle.Center) < reach) _blocked[z * _size + x] = true;
		}
	}

	private Vector2I ToCell(Vector3 p) =>
		new(Mathf.Clamp(Mathf.FloorToInt((p.X + _half) / Cell), 0, _size - 1), Mathf.Clamp(Mathf.FloorToInt((p.Z + _half) / Cell), 0, _size - 1));

	private Vector3 ToWorld(int x, int z) => new((x + .5f) * Cell - _half, 0, (z + .5f) * Cell - _half);

	private bool Blocked(int x, int z) => x < 0 || z < 0 || x >= _size || z >= _size || _blocked[z * _size + x];

	public bool Blocked(Vector3 p) { var c = ToCell(p); return Blocked(c.X, c.Y); }

	// True when a vehicle can drive straight from a to b without entering a blocked cell.
	// The cell the vehicle starts in is ignored, so one brushing an obstacle can still drive away from it.
	public bool Clear(Vector3 a, Vector3 b)
	{
		var start = ToCell(a);
		var delta = new Vector3(b.X - a.X, 0, b.Z - a.Z);
		int steps = Mathf.CeilToInt(delta.Length() / (Cell * .5f));
		for (int i = 1; i <= steps; i++)
		{
			var cell = ToCell(a + delta * (i / (float)steps));
			if (cell != start && Blocked(cell.X, cell.Y)) return false;
		}
		return true;
	}

	// Closest free cell to c, searched in growing squares; null if the area is solid.
	private Vector2I? NearestFree(Vector2I c)
	{
		for (int r = 0; r <= SearchRadius; r++)
		{
			Vector2I? best = null; int bestDistance = int.MaxValue;
			for (int z = c.Y - r; z <= c.Y + r; z++)
				for (int x = c.X - r; x <= c.X + r; x++)
				{
					if (Mathf.Max(Mathf.Abs(x - c.X), Mathf.Abs(z - c.Y)) != r || Blocked(x, z)) continue;
					int distance = (x - c.X) * (x - c.X) + (z - c.Y) * (z - c.Y);
					if (distance < bestDistance) { bestDistance = distance; best = new(x, z); }
				}
			if (best != null) return best;
		}
		return null;
	}

	// Waypoints from one point to another around blocked cells (the last one is the goal itself, or the
	// free spot nearest to it), or null when there is no way through.
	public List<Vector3>? FindPath(Vector3 fromPoint, Vector3 toPoint)
	{
		if (NearestFree(ToCell(fromPoint)) is not { } start || NearestFree(ToCell(toPoint)) is not { } goal) return null;
		_search++; _open.Clear();
		int startIndex = start.Y * _size + start.X, goalIndex = goal.Y * _size + goal.X;
		Visit(startIndex, 0, -1);
		_open.Enqueue(startIndex, Heuristic(start, goal));
		int expansions = 0;
		while (_open.Count > 0 && expansions++ < MaxExpansions)
		{
			int current = _open.Dequeue();
			if (_closed[current]) continue;
			_closed[current] = true;
			if (current == goalIndex) return Straighten(current, fromPoint, goal == ToCell(toPoint) ? toPoint : ToWorld(goal.X, goal.Y));
			int cx = current % _size, cz = current / _size;
			for (int dz = -1; dz <= 1; dz++)
				for (int dx = -1; dx <= 1; dx++)
				{
					if (dx == 0 && dz == 0) continue;
					int nx = cx + dx, nz = cz + dz;
					// Diagonal moves may not cut the corner of a blocked cell.
					if (Blocked(nx, nz) || dx != 0 && dz != 0 && (Blocked(cx + dx, cz) || Blocked(cx, cz + dz))) continue;
					int next = nz * _size + nx;
					float cost = _cost[current] + (dx != 0 && dz != 0 ? 1.4142f : 1);
					if (_stamp[next] == _search && (_closed[next] || cost >= _cost[next])) continue;
					Visit(next, cost, current);
					_open.Enqueue(next, cost + Heuristic(new(nx, nz), goal));
				}
		}
		return null;
	}

	private void Visit(int index, float cost, int from)
	{
		if (_stamp[index] != _search) { _stamp[index] = _search; _closed[index] = false; }
		_cost[index] = cost; _from[index] = from;
	}

	private static float Heuristic(Vector2I a, Vector2I b)
	{
		int dx = Mathf.Abs(a.X - b.X), dz = Mathf.Abs(a.Y - b.Y);
		return Mathf.Max(dx, dz) + .4142f * Mathf.Min(dx, dz);
	}

	// Keeps only the cells where the route has to turn: from each kept point, jump to the farthest
	// later point still in a straight, clear line.
	private List<Vector3> Straighten(int goalIndex, Vector3 fromPoint, Vector3 goalPoint)
	{
		var cells = new List<Vector3>();
		for (int i = goalIndex; i != -1; i = _from[i]) cells.Add(ToWorld(i % _size, i / _size));
		cells.Reverse();
		cells[^1] = goalPoint;
		var path = new List<Vector3>();
		var anchor = fromPoint;
		int index = 0;
		while (index < cells.Count - 1)
		{
			int far = index + 1;
			while (far + 1 < cells.Count && Clear(anchor, cells[far + 1])) far++;
			path.Add(cells[far]); anchor = cells[far]; index = far;
		}
		if (path.Count == 0) path.Add(goalPoint);
		return path;
	}
}
