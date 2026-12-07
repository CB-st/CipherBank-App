// <copyright file="PrefsRecipientBootstrapStateStore.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

namespace CipherBank_app.Persist;

/// <summary>Persists account-bootstrap preferences and recipients through their individual stores.</summary>
internal sealed class PrefsRecipientBootstrapStateStore(IPrefsStore prefsStore, IRecipientRepository recipientsRepo)
    : IAccountBootstrapStateStore
{
    /// <inheritdoc />
    public async Task CommitAsync(UserPrefs prefs, IReadOnlyList<AchRecipientRow> recipients, CancellationToken ct)
    {
        await prefsStore.SaveAsync(prefs, ct).ConfigureAwait(false);
        foreach (AchRecipientRow row in recipients)
        {
            await recipientsRepo.UpsertAsync(row, ct).ConfigureAwait(false);
        }
    }
}
