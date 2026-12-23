using System;

namespace Codewhale.AIProduction
{
    /// <summary>
    /// Wire-format request DTO. Field names are part of the stable
    /// schemaVersion 1 compatibility contract and must not change.
    /// </summary>
    [Serializable]
    public class AiRequestData
    {
        public string op;
        public string path;
        public string targetPath;
        public bool empty;
        public string dirtyPolicy;
        public bool additive;
        public bool enabled;
        public string shader;
        public float r;
        public float g;
        public float b;
        public float a;
        public string text;
        public string requestId;
    }

    public class AiOpException : Exception
    {
        public string Code;
        public string DataJson;

        public AiOpException(string code, string message, string dataJson = null) : base(message)
        {
            Code = code;
            DataJson = dataJson;
        }
    }
}
