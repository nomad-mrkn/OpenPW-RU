using System;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

static class SourceChecksums
{
	public static void Print(string enginePath)
	{
		var sha256 = new Guid("8829d00f-11b8-4213-878b-770e8597ac16");
		foreach (var name in new[] { "OpenRA.Game", "OpenRA.Mods.Common", "OpenRA.Mods.Pw" })
		{
			using var dll = File.OpenRead(Path.Combine(enginePath, name + ".dll"));
			using var pe = new PEReader(dll);
			var entry = pe.ReadDebugDirectory().Single(e => e.Type == DebugDirectoryEntryType.CodeView);
			var signature = pe.ReadCodeViewDebugDirectoryData(entry);

			using var pdb = File.OpenRead(Path.Combine(enginePath, name + ".pdb"));
			using var provider = MetadataReaderProvider.FromPortablePdbStream(pdb);
			var reader = provider.GetMetadataReader();
			var id = new BlobContentId(reader.DebugMetadataHeader.Id);
			if (id.Guid != signature.Guid || id.Stamp != entry.Stamp)
				throw new InvalidDataException($"Portable PDB does not match {name}.dll.");

			foreach (var handle in reader.Documents)
			{
				var document = reader.GetDocument(handle);
				var path = reader.GetString(document.Name).Replace('\\', '/');
				if (reader.GetGuid(document.HashAlgorithm) == sha256)
					Console.WriteLine($"{path}\t{Convert.ToHexString(reader.GetBlobBytes(document.Hash)).ToLowerInvariant()}");
			}
		}
	}
}
