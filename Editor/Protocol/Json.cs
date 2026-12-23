using UnityEngine;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Single place for JSON parsing so the serializer can be swapped later
    /// without touching protocol callers.
    /// </summary>
    public static class Json
    {
        public static AiRequestData ParseRequest(string json)
        {
            return JsonUtility.FromJson<AiRequestData>(json);
        }
    }
}
