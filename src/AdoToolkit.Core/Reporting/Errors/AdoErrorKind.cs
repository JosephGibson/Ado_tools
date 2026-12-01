namespace AdoToolkit.Core.Reporting.Errors;

// Whether an error says something about the test, or about its environment: a generic rule, built
// in or configured, names a generic error.
public enum AdoErrorKind
{
    Specific,
    Generic,
}