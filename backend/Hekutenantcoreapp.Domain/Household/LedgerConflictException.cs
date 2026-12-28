using Hekutenantcoreapp.Domain.Exceptions;

namespace Hekutenantcoreapp.Domain.Household;

// Someone else changed or deleted the record first. The API answers 409 instead of 400, so a
// client can tell this apart from a mistake in the data.
public class LedgerConflictException(string message) : UserMessageException(message);
