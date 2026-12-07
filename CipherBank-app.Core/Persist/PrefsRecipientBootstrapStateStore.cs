// <copyright file="PrefsRecipientBootstrapStateStore.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

namespace CipherBank_app.Persist;

/// <summary>Persists account-bootstrap preferences and recipients through their individual stores.</summary>
internal sealed class PrefsRecipientBootstrapStateStore(IPrefsStore prefs, IRecipientRepository recipients)
    : IAccountBootstrapStateStore
{
    /// <inheritdoc />
    public async Task CommitAsync(UserPrefs mergedPrefs, IReadOnlyList<AchRecipientRow> rows, CancellationToken ct)
    {
        await prefs.SaveAsync(mergedPrefs, ct).ConfigureAwait(false);
        foreach (AchRecipientRow row in rows)
        {
            await recipients.UpsertAsync(row, ct).ConfigureAwait(false);
        }
    }
}
