using System;
using System.IO;
using MelonLoader.Utils;
using UnityEngine;

namespace BackpackLocks
{
    internal static class QuestSummonIcon
    {
        private const string ResourceName = "BackpackLocks.QuestSummonIcon.mesh";

        internal static Mesh Load()
        {
            try
            {
                using Stream icon = OpenMesh();
                if (icon == null) return null;
                using var reader = new BinaryReader(icon);
                ReadMeshData(reader, out Vector3[] vertices, out int[][] triangles);

                var mesh = new Mesh { name = "Quest Summon Bag", vertices = vertices, subMeshCount = triangles.Length };
                for (int part = 0; part < triangles.Length; part++) mesh.SetTriangles(triangles[part], part);
                mesh.RecalculateNormals();
                BackpackLocksMod.Log.Msg("Loaded the Quest Summon Bag icon.");
                return mesh;
            }
            catch (Exception error)
            {
                BackpackLocksMod.Log.Warning("Could not load the Quest Summon Bag icon: " + error.Message);
                return null;
            }
        }

        private static Stream OpenMesh()
        {
            Stream embedded = typeof(QuestSummonIcon).Assembly.GetManifestResourceStream(ResourceName);
            if (embedded != null) return embedded;

            string path = Path.Combine(MelonEnvironment.UserDataDirectory, "BackpackLocks", "QuestSummonIcon.mesh");
            return File.Exists(path) ? File.OpenRead(path) : null;
        }

        private static void ReadMeshData(BinaryReader reader, out Vector3[] vertices, out int[][] triangles)
        {
            if (reader.BaseStream.Length > 512 * 1024 || reader.ReadUInt32() != 0x31495351u)
                throw new InvalidDataException("Unrecognized summon icon mesh.");

            int count = reader.ReadInt32();
            if (count <= 0 || count > 10000) throw new InvalidDataException("Invalid summon icon vertex count.");
            vertices = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                var point = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                if (!(point.sqrMagnitude < 1f)) throw new InvalidDataException("Invalid summon icon vertex.");
                vertices[i] = point;
            }

            triangles = new int[3][];
            for (int part = 0; part < triangles.Length; part++)
            {
                int length = reader.ReadInt32();
                if (length <= 0 || length > 24000 || length % 3 != 0)
                    throw new InvalidDataException("Invalid summon icon index count.");
                var indices = new int[length];
                for (int i = 0; i < length; i++)
                {
                    int index = reader.ReadInt32();
                    if (index < 0 || index >= count) throw new InvalidDataException("Invalid summon icon index.");
                    indices[i] = index;
                }
                triangles[part] = indices;
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Unexpected summon icon data.");
        }
    }
}
