namespace WordOs.Domain.Common;

/// <summary>A group of settings the Owner may change from the admin site.</summary>
public interface IOwnerSettings
{
    /// <summary>What is wrong with these values, by field; empty when nothing is.</summary>
    IReadOnlyDictionary<string, string[]> Problems();
}
