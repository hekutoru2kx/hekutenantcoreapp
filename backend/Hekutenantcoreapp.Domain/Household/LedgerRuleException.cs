using Hekutenantcoreapp.Domain.Exceptions;

namespace Hekutenantcoreapp.Domain.Household;

// Code is the key of the message. It is the same in every language, so a phone can react to it.
public class LedgerRuleException(string code, string message) : UserMessageException(message)
{
    public string Code { get; } = code;
}
