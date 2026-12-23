using System;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Isolates Unity-version-sensitive API usage (compiler message shape,
    /// compilation-failed flag, SessionState keys) from module logic.
    /// </summary>
    public static class UnityVersionAdapter
    {
        public static bool IsCompilationFailed()
        {
            return EditorUtility.scriptCompilationFailed;
        }

        public static bool IsCompilerError(CompilerMessage message)
        {
            // 2022.3: CompilerMessage has "type" (CompilerMessageType), not "severity".
            return message.type == CompilerMessageType.Error;
        }

        public static string UnityVersion
        {
            get { return Application.unityVersion; }
        }
    }
}
