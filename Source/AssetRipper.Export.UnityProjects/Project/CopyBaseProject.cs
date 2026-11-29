using AssetRipper.Export.Configuration;
using AssetRipper.Export.UnityProjects.Configuration;
using AssetRipper.Import.Logging;
using AssetRipper.Import.Structure.Assembly.Managers;
using AssetRipper.Processing;
using System;
using System.Collections.Generic;
using System.IO.Compression;
using AsmResolver.DotNet;

namespace AssetRipper.Export.UnityProjects.Project 
{
	public sealed class CopyBaseProject : IPostExporter
	{
		private static string RIFT_PROJECT_PATH = "Resources/BaseRiftProject.zip";
		public static List<string> PluginsToCopy = new List<string>()
        {
            "ALINE",
            "andywiecko.BurstTriangulator",
            "Clipper2Lib",
            "Coffee.SoftMaskForUGUI",
            "Coffee.SoftMaskForUGUI.R",
            "Discord.Sdk",
            "Drawing",
            "Facepunch.Steamworks.Win64",
            "Pathfinding.Ionic.Zip.Reduced",
            "Rewired_Core",
            "Rewired.UnityInputSystem",
            "Rewired_Windows",
            "SeppePeelman.EditorTools.SurfaceAlignTool",
            "Shipmate.Porting.Addons",
            "Shipmate.Porting.Base",
            "Shipmate.Porting.Logs",
            "Shipmate.Porting.MockedPlatform",
            "Shipmate.Utilities",
            "Sirenix.OdinInspector.Attributes",
            "Sirenix.Serialization.Config",
            "Sirenix.Serialization",
            "Sirenix.Utilities",
            "UniTask.Addressables",
            "UniTask",
            "UniTask.DOTween",
            "UniTask.Linq",
            "UniTask.TextMeshPro",
            "UnityMeshDecimation",
            "WFowler1.BspImporter.Runtime",
            "XNode",
        };

		public void DoPostExport(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
		{
			DeleteScripts(settings, fileSystem);
			FixPerkScript(settings, fileSystem);
			
			string baseProjectPath = RIFT_PROJECT_PATH;
			if (!File.Exists(baseProjectPath))
			{
				Logger.Error($"Could not find the required file: {baseProjectPath}");
				throw new IOException($"Could not find the required file: {baseProjectPath}");
			}

			using (ZipArchive zip = new ZipArchive(File.Open(baseProjectPath, FileMode.Open, FileAccess.Read), ZipArchiveMode.Read))
			{
				zip.ExtractToDirectory(settings.ProjectRootPath, true);
			}
			
			ReplaceShaderCopiesWithZipFiles(baseProjectPath, settings, fileSystem);
			CopyModsFolder(gameData, settings, fileSystem);
		}

		private void DeleteScripts(FullConfiguration settings, FileSystem fileSystem)
		{
			List<string> scriptsToKeep = new List<string>()
			{
				"Assembly-CSharp",
				"Assembly-CSharp-firstpass",
				"BakeryRuntimeAssembly",
				"DarkMachineUI",
				"DOTween",
				"Febucci.Attributes.Runtime",
				"Febucci.TextAnimator.Runtime",
				"Febucci.TextAnimator.TMP.Runtime",
				"PrefabBaker",
			};
			
			string scriptsDirectory = fileSystem.Path.Join(settings.AssetsPath, "Scripts");
			if (!Directory.Exists(scriptsDirectory))
				return;
			
            foreach (string dir in Directory.GetDirectories(scriptsDirectory))
            {
            	if (!scriptsToKeep.Contains(Path.GetFileName(dir)))
            		Directory.Delete(dir, true);
            }
            
            // Delete generated JobReflectionRegistration files
            foreach (string file in Directory.GetFiles(
	                     scriptsDirectory,
	                     "__JobReflectionRegistrationOutput__*.cs",
	                     SearchOption.AllDirectories))
            {
	            File.Delete(file);
            }

            var unityFolder = Path.Combine(scriptsDirectory, "Assembly-CSharp", "Unity");
            if (Directory.Exists(unityFolder))
	            Directory.Delete(unityFolder, true);
            
            var rewiredDemosFolder = Path.Combine(scriptsDirectory, "Assembly-CSharp", "Rewired", "Demos");
            if (Directory.Exists(rewiredDemosFolder))
	            Directory.Delete(rewiredDemosFolder, true);
            
            var unityFolderMetaFile = unityFolder + ".meta";
            if (File.Exists(unityFolderMetaFile))
	            File.Delete(unityFolderMetaFile);

            var rewiredDemosFolderMetaFile = rewiredDemosFolder + ".meta";
            if (File.Exists(rewiredDemosFolderMetaFile))
	            File.Delete(rewiredDemosFolderMetaFile);
		}
		
		private void ReplaceShaderCopiesWithZipFiles(string zipPath, FullConfiguration settings, FileSystem fileSystem)
		{
			// Load all .shader files from Assets/Shader inside the zip
			// Then replace the copies like xshader_0.shader with the original copy while keeping the name correctly
			Dictionary<string, byte[]> zipShaders = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

			using (ZipArchive archive = ZipFile.OpenRead(zipPath))
			{
				foreach (ZipArchiveEntry entry in archive.Entries)
				{
					if (!entry.FullName.StartsWith("Assets/Shader/", StringComparison.OrdinalIgnoreCase))
						continue;

					if (!entry.FullName.EndsWith(".shader", StringComparison.OrdinalIgnoreCase))
						continue;

					string fileName = Path.GetFileName(entry.FullName);
					using (Stream s = entry.Open())
					using (MemoryStream ms = new MemoryStream())
					{
						s.CopyTo(ms);
						zipShaders[fileName] = ms.ToArray();
					}
				}
			}

			string shadersDirectory = fileSystem.Path.Join(settings.AssetsPath, "Shader");
			if (!Directory.Exists(shadersDirectory))
				Directory.CreateDirectory(shadersDirectory);
			
			// Read target folder and replace xshader_0.shader with xshader.shader from zip
			foreach (string filePath in Directory.EnumerateFiles(shadersDirectory, "*.shader", SearchOption.TopDirectoryOnly))
			{
				string fileName = Path.GetFileName(filePath);

				string nameWithoutExt = Path.GetFileNameWithoutExtension(fileName);

				// Find last underscore
				int underscoreIndex = nameWithoutExt.LastIndexOf('_');
				if (underscoreIndex == -1)
					continue;

				// Check if suffix is a number
				string suffix = nameWithoutExt.Substring(underscoreIndex + 1);
				if (!int.TryParse(suffix, out _))
					continue;

				// Base name (before _number)
				string baseName = nameWithoutExt.Substring(0, underscoreIndex);
				string sourceName = baseName + ".shader";

				if (zipShaders.TryGetValue(sourceName, out byte[] data))
				{
					File.WriteAllBytes(filePath, data);
				}
			}
		}
		
		private void CopyModsFolder(GameData gameData, FullConfiguration settings, FileSystem fileSystem)
		{
			var modsDirectory = fileSystem.Path.Join(gameData.PlatformStructure.GameDataPath, "Mods");
			var destDirectory = fileSystem.Path.Join(settings.AssetsPath, "Mods");

			if (!Directory.Exists(modsDirectory))
				return;

			if (!Directory.Exists(destDirectory))
				Directory.CreateDirectory(destDirectory);
			
			string toolsDirectory = Path.Combine(modsDirectory, "Tools");
			
			foreach (string filePath in Directory.EnumerateFiles(modsDirectory, "*", SearchOption.AllDirectories))
			{
				// Skip Mods/Tools
				if (filePath.StartsWith(toolsDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				
				string relativePath = Path.GetRelativePath(modsDirectory, filePath);
				string destinationPath = Path.Combine(destDirectory, relativePath);

				string? destinationFolder = Path.GetDirectoryName(destinationPath);
				if (!string.IsNullOrEmpty(destinationFolder))
					Directory.CreateDirectory(destinationFolder);

				File.Copy(filePath, destinationPath, true);	
			}
		}

		private void FixPerkScript(FullConfiguration settings, FileSystem fileSystem)
		{
			string assemblyCSharpDirectory = fileSystem.Path.Join(settings.AssetsPath, "Scripts", "Assembly-CSharp");
			if (!Directory.Exists(assemblyCSharpDirectory))
				return;

			string perkFile = fileSystem.Path.Join(assemblyCSharpDirectory, "Perk.cs");
			if (!File.Exists(perkFile))
				return;

			string modifiedFile = File.ReadAllText(perkFile);

			string oldText = @"
		if (ENT_Player.GetPlayer() != null)
		{
			this = ENT_Player.GetPlayer().GetPerk(id);
		}
		if (this == null)
		{
			stackAmount = 0;
			this = this;
		}
";
			string newText = @"
		Perk playerPerk = ENT_Player.GetPlayer().GetPerk(id);
";
			modifiedFile = modifiedFile.Replace(oldText, newText);
			
			modifiedFile = modifiedFile.Replace("if (this == null)", "if (playerPerk == null)");
			modifiedFile = modifiedFile.Replace(
				"foreach (BuffContainer.Buff buff3 in this.buff.buffs)",
				"foreach (BuffContainer.Buff buff3 in playerPerk.buff.buffs)");
			
			modifiedFile = modifiedFile.Replace(
				"for (int i = 0; i < stackAmount; i++)",
				"for (int i = 0; i < playerPerk.stackAmount; i++)");

			modifiedFile = modifiedFile.Replace(
				"float num2 = multiplierCurve.Evaluate((float)stackAmount / (float)stackMax);",
				"float num2 = multiplierCurve.Evaluate((float)playerPerk.stackAmount / (float)stackMax);");
			
			
			File.WriteAllText(perkFile, modifiedFile);
		}
	}
}
