namespace SharedKernel.AI.Models.Tests.Unit;

/// <summary>Answers in the shape that the specifications and providers document.</summary>
internal static class RecordedAnswers
{
    /// <summary>An Open Responses answer with one text.</summary>
    internal const string ResponsesText = """
        {"id":"resp_1","object":"response","created_at":1797674400,"status":"completed","incomplete_details":null,"error":null,"model":"small-model-2026",
         "output":[{"type":"message","id":"msg_1","status":"completed","role":"assistant","content":[{"type":"output_text","text":"Hello","annotations":[]}]}],
         "usage":{"input_tokens":60,"output_tokens":18,"total_tokens":78,"input_tokens_details":{"cached_tokens":5},"output_tokens_details":{"reasoning_tokens":7}}}
        """;

    /// <summary>An Open Responses answer that reasons and calls a tool.</summary>
    internal const string ResponsesToolCall = """
        {"id":"resp_1","object":"response","created_at":1797674400,"status":"completed","incomplete_details":null,"error":null,"model":"small-model",
         "output":[{"type":"reasoning","id":"rs_1","summary":[{"type":"summary_text","text":"Look at the file."}],"encrypted_content":"c2VhbGVk"},
                   {"type":"vendor:search_call","id":"x_1"},
                   {"type":"function_call","id":"fc_1","call_id":"call_1","name":"read_file","arguments":"{\"path\":\"README.md\"}","status":"completed"}],
         "usage":{"input_tokens":60,"output_tokens":18,"total_tokens":78}}
        """;

    /// <summary>A chat completions answer with one text.</summary>
    internal const string ChatText = """
        {"id":"chat_1","object":"chat.completion","created":1797674400,"model":"small-model-2026",
         "choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"Hello"}}],
         "usage":{"prompt_tokens":60,"completion_tokens":18,"total_tokens":78,"prompt_tokens_details":{"cached_tokens":5},"completion_tokens_details":{"reasoning_tokens":7}}}
        """;

    /// <summary>A chat completions answer that reasons and calls a tool.</summary>
    internal const string ChatToolCall = """
        {"id":"chat_1","created":1797674400,"model":"small-model",
         "choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","content":null,"reasoning_content":"Look at the file.",
           "tool_calls":[{"id":"call_1","type":"function","function":{"name":"read_file","arguments":"{\"path\":\"README.md\"}"}}]}}]}
        """;
}
