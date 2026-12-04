using UnityEngine;

namespace MeowDeep.PuzzleRooms
{
    /// <summary>Host-authoritative route. Cell coordinates follow the authored field, including rotated rooms.</summary>
    [DisallowMultipleComponent]
    public sealed class OrderedCrateRoute : Mechanism
    {
        [SerializeField] PhysicsProp crate;
        [SerializeField] Transform[] steps;
        [SerializeField] SkinnedMeshRenderer[] tiles;
        [SerializeField] PressurePlate goal;
        const int Columns = 4, Rows = 6;
        readonly int[] ordered = new int[10];
        readonly int[] shapes = new int[Columns * Rows];
        int occupied = -1;
        Collider crateCollider;
        Vector3 first, column, row;

        public PhysicsProp Crate => crate;
        public Transform[] Steps => steps;
        public SkinnedMeshRenderer[] Tiles => tiles;
        public int Completed { get; private set; }
        protected override int Value => Completed * 32 + occupied + 1;

        protected override void Awake()
        {
            base.Awake();
            first = tiles[0].bounds.center;
            column = Horizontal(tiles[1].bounds.center - first);
            row = Horizontal(tiles[Columns].bounds.center - first);
            for (int i = 0; i < tiles.Length; i++) shapes[i] = tiles[i].sharedMesh.GetBlendShapeIndex("Pressed");
            for (int i = 0; i < steps.Length; i++) ordered[i] = Cell(steps[i].position);
            crateCollider = crate.GetComponent<Collider>();
        }

        static Vector3 Horizontal(Vector3 p) => new Vector3(p.x, 0, p.z);
        int Cell(Vector3 point)
        {
            Vector3 offset = point - first;
            int x = Mathf.RoundToInt(Vector3.Dot(offset, column) / column.sqrMagnitude);
            int z = Mathf.RoundToInt(Vector3.Dot(offset, row) / row.sqrMagnitude);
            return x >= 0 && x < Columns && z >= 0 && z < Rows ? z * Columns + x : -1;
        }

        void ShowCell(int next)
        {
            if (occupied == next) return;
            if (occupied >= 0) tiles[occupied].SetBlendShapeWeight(shapes[occupied], 0f);
            occupied = next;
            if (next >= 0) tiles[next].SetBlendShapeWeight(shapes[next], 100f);
        }

        protected override void Receive(int value)
        {
            Completed = value / 32;
            ShowCell(value % 32 - 1);
        }

        protected override bool Evaluate(WorldState state, float dt)
        {
            var bounds = crateCollider.bounds;
            int cell = Cell(crate.Body.position);
            if (cell >= 0 && Mathf.Abs(bounds.min.y - tiles[cell].bounds.max.y) > .20f) cell = -1;
            if (Completed == steps.Length)
            {
                ShowCell(cell);
                return true;
            }
            if (cell == occupied) return false;
            if (cell >= 0 && cell == ordered[Completed])
            {
                Completed++;
                ShowCell(cell);
                if (Completed == steps.Length) goal.MinWeight = 5f;
                return Completed == steps.Length;
            }
            crate.ReturnToStart();
            Completed = 0;
            ShowCell(-1);
            return false;
        }
    }
}
