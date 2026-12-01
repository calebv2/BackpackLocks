using System;
using System.IO;
using MelonLoader.Utils;
using UnityEngine;

namespace BackpackLocks;

internal static class QuestSummonIcon
{
	private const string ResourceName = "BackpackLocks.QuestSummonIcon.mesh";

	internal static Mesh Load()
	{
		try
		{
			using Stream stream = OpenMesh();
			if (stream == null)
			{
				return null;
			}
			using BinaryReader reader = new BinaryReader(stream);
			ReadMeshData(reader, out var vertices, out var triangles);
			Mesh mesh = new Mesh
			{
				name = "Quest Summon Bag",
				vertices = vertices,
				subMeshCount = triangles.Length
			};
			for (int i = 0; i < triangles.Length; i++)
			{
				mesh.SetTriangles(triangles[i], i);
			}
			mesh.RecalculateNormals();
			BackpackLocksMod.Log.Msg("Loaded the Quest Summon Bag icon.");
			return mesh;
		}
		catch (Exception ex)
		{
			BackpackLocksMod.Log.Warning("Could not load the Quest Summon Bag icon: " + ex.Message);
			return null;
		}
	}

	private static Stream OpenMesh()
	{
		Stream manifestResourceStream = typeof(QuestSummonIcon).Assembly.GetManifestResourceStream("BackpackLocks.QuestSummonIcon.mesh");
		if (manifestResourceStream != null)
		{
			return manifestResourceStream;
		}
		string path = Path.Combine(MelonEnvironment.UserDataDirectory, "BackpackLocks", "QuestSummonIcon.mesh");
		if (!File.Exists(path))
		{
			return null;
		}
		return File.OpenRead(path);
	}

	private static void ReadMeshData(BinaryReader reader, out Vector3[] vertices, out int[][] triangles)
	{
		if (reader.BaseStream.Length > 524288 || reader.ReadUInt32() != 826889041)
		{
			throw new InvalidDataException("Unrecognized summon icon mesh.");
		}
		int num = reader.ReadInt32();
		if (num <= 0 || num > 10000)
		{
			throw new InvalidDataException("Invalid summon icon vertex count.");
		}
		vertices = new Vector3[num];
		for (int i = 0; i < num; i++)
		{
			Vector3 vector = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
			if (!(vector.sqrMagnitude < 1f))
			{
				throw new InvalidDataException("Invalid summon icon vertex.");
			}
			vertices[i] = vector;
		}
		triangles = new int[3][];
		for (int j = 0; j < triangles.Length; j++)
		{
			int num2 = reader.ReadInt32();
			if (num2 <= 0 || num2 > 24000 || num2 % 3 != 0)
			{
				throw new InvalidDataException("Invalid summon icon index count.");
			}
			int[] array = new int[num2];
			for (int k = 0; k < num2; k++)
			{
				int num3 = reader.ReadInt32();
				if (num3 < 0 || num3 >= num)
				{
					throw new InvalidDataException("Invalid summon icon index.");
				}
				array[k] = num3;
			}
			triangles[j] = array;
		}
		if (reader.BaseStream.Position != reader.BaseStream.Length)
		{
			throw new InvalidDataException("Unexpected summon icon data.");
		}
	}
}
