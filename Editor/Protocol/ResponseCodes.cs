namespace Codewhale.AIProduction
{
    public static class ResponseCodes
    {
        public const string OK = "OK";
        public const string BAD_REQUEST = "BAD_REQUEST";
        public const string UNKNOWN_OP = "UNKNOWN_OP";
        public const string EXCEPTION = "EXCEPTION";
        public const string NO_REQUEST = "NO_REQUEST";

        public const string PATH_REQUIRED = "PATH_REQUIRED";
        public const string INVALID_PATH = "INVALID_PATH";
        public const string PATH_EXISTS = "PATH_EXISTS";
        public const string PATH_IS_FILE = "PATH_IS_FILE";
        public const string PARENT_MISSING = "PARENT_MISSING";
        public const string NOT_FOUND = "NOT_FOUND";
        public const string NOT_LOADED = "NOT_LOADED";

        public const string PROTECTED_PATH = "PROTECTED_PATH";
        public const string PROTECTED_DIRTY_SCENE = "PROTECTED_DIRTY_SCENE";
        public const string DIRTY_SCENES = "DIRTY_SCENES";
        public const string INVALID_POLICY = "INVALID_POLICY";
        public const string DISCARD_NOT_ALLOWED = "DISCARD_NOT_ALLOWED";
        public const string SAVE_FAILED = "SAVE_FAILED";
        public const string OTHER_SCENES_CHANGED = "OTHER_SCENES_CHANGED";

        public const string SHADER_NOT_FOUND = "SHADER_NOT_FOUND";
        public const string DISCARD_FAILED = "DISCARD_FAILED";
        public const string VERIFY_FAILED = "VERIFY_FAILED";
        public const string REMOVE_NOT_ALLOWED = "REMOVE_NOT_ALLOWED";

        public const string PROFILE_MISSING = "PROFILE_MISSING";
        public const string PROFILE_INVALID = "PROFILE_INVALID";

        public const string AUDIT_UNAVAILABLE = "AUDIT_UNAVAILABLE";
        public const string INTERRUPTED = "INTERRUPTED";
        public const string IN_PROGRESS = "IN_PROGRESS";
        public const string BASELINE_MISSING = "BASELINE_MISSING";

        public const string ADAPTER_UNAVAILABLE = "ADAPTER_UNAVAILABLE";
        public const string ADAPTER_INVALID = "ADAPTER_INVALID";
        public const string ADAPTER_SWITCH_DENIED = "ADAPTER_SWITCH_DENIED";
    }
}
