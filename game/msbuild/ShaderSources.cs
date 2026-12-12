// The shader source hash in setup's pipeline warm-up key (scripts/PipelineWarmup.cs). Compiled two ways: by the game
// project's Ms2ShaderSourceHash target, as an inline task (RoslynCodeTaskFactory, against netstandard) that puts the hash
// in the game assembly's metadata, and by Ms2.Formats.Tests with MS2_NO_MSBUILD_TASK, which tests the hash. The game
// project itself does not compile it (Compile Remove="msbuild/**").
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Ms2Godot.Build
{
    /// <summary>
    /// The sources the game's pipelines are made from: the shader files and the C# files that hold shader code in their
    /// strings (spatial, canvas and sky shaders made in code, the compute shaders, the defines put into a shader file's
    /// code). A C# file holds shader code when a string in it starts with "shader_type ", "#version " or "#define ".
    /// The hash is over the files' paths, relative to the project and with '/', and their text with "\n" line ends, in
    /// path order, so builds on any system and checkout of the same sources agree; a change to any of those files, a file
    /// added or one taken away changes it.
    /// </summary>
    public static class ShaderSources
    {
        static readonly string[] Markers = { "\"shader_type ", "\"#version ", "\"#define " };

        /// <summary>The file at <paramref name="path"/> with <paramref name="text"/> is one of the sources.</summary>
        public static bool IsSource(string path, string text) =>
            !path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || Markers.Any(m => text.IndexOf(m, StringComparison.Ordinal) >= 0);

        /// <summary>The hash of <paramref name="files"/> (paths relative to the project, and their text): 16 hex digits.</summary>
        public static string Hash(IEnumerable<KeyValuePair<string, string>> files)
        {
            var all = new StringBuilder();
            foreach (var f in files.Select(f => new KeyValuePair<string, string>(f.Key.Replace('\\', '/'), f.Value))
                                   .OrderBy(f => f.Key, StringComparer.Ordinal))
                all.Append(f.Key).Append('\n').Append(f.Value.Replace("\r\n", "\n")).Append('\0');
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString()));
                return string.Concat(h.Take(8).Select(b => b.ToString("x2")));
            }
        }
    }

#if !MS2_NO_MSBUILD_TASK
    /// <summary>The game project's task: <see cref="ShaderSources.Hash"/> over those of <see cref="Files"/> that are
    /// sources and lie under <see cref="Root"/>.</summary>
    public sealed class Ms2ShaderSourceHash : Microsoft.Build.Utilities.Task
    {
        [Microsoft.Build.Framework.Required] public Microsoft.Build.Framework.ITaskItem[] Files { get; set; }
        [Microsoft.Build.Framework.Required] public string Root { get; set; }
        [Microsoft.Build.Framework.Output] public string Hash { get; set; }

        public override bool Execute()
        {
            string root = Path.GetFullPath(Root).TrimEnd('/', '\\') + Path.DirectorySeparatorChar;
            var files = new List<KeyValuePair<string, string>>();
            foreach (string path in Files.Select(f => f.GetMetadata("FullPath")).Distinct(StringComparer.Ordinal))
            {
                if (!path.StartsWith(root, StringComparison.Ordinal) || !File.Exists(path)) continue;
                string text = File.ReadAllText(path);
                if (ShaderSources.IsSource(path, text)) files.Add(new KeyValuePair<string, string>(path.Substring(root.Length), text));
            }
            Hash = ShaderSources.Hash(files);
            Log.LogMessage(Microsoft.Build.Framework.MessageImportance.Low, $"shader source hash {Hash} over {files.Count} files");
            return true;
        }
    }
#endif
}
