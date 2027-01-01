namespace SupportAssistant.Llm;

/// <summary>The service answered, but not in a form that can be used.</summary>
public class LlmResponseException(string message, Exception? inner = null) : Exception(message, inner);

public class LlmQuotaExceededException() : Exception("The daily limit of LLM calls is used up.");
