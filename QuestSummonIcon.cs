using System;
using System.IO;
using MelonLoader.Utils;
using UnityEngine;

namespace BackpackLocks
{
    internal static class QuestSummonIcon
    {
        internal static Mesh Load()
        {
            string path = Path.Combine(MelonEnvironment.UserDataDirectory, "BackpackLocks", "QuestSummonIcon.mesh");
            if (!File.Exists(path)) return null;

            try
            {
                using var reader = new BinaryReader(File.OpenRead(path));
                if (reader.BaseStream.Length > 512 * 1024 || reader.ReadUInt32() != 0x31495351u)
                    throw new InvalidDataException("Unrecognized summon icon mesh.");

                int count = reader.ReadInt32();
                if (count <= 0 || count > 10000) throw new InvalidDataException("Invalid summon icon vertex count.");
                var vertices = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    var point = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    if (!(point.sqrMagnitude < 1f)) throw new InvalidDataException("Invalid summon icon vertex.");
                    vertices[i] = point;
                }

                var triangles = new int[3][];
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

                var mesh = new Mesh { name = "Quest Summon Bag", vertices = vertices, subMeshCount = triangles.Length };
                for (int part = 0; part < triangles.Length; part++) mesh.SetTriangles(triangles[part], part);
                mesh.RecalculateNormals();
                BackpackLocksMod.Log.Msg("Loaded the local Quest Summon Bag icon.");
                return mesh;
            }
            catch (Exception error)
            {
                BackpackLocksMod.Log.Warning("Could not load the local Quest Summon Bag icon: " + error.Message);
                return null;
            }
        }
    }
}
