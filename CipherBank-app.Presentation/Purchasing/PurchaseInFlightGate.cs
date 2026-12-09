// <copyright file="PurchaseInFlightGate.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

namespace CipherBank.Presentation.Purchasing;

// FENCE: This gate outlives page and view model instances so a remounted Buy page cannot start a second purchase.

/// <summary>
/// Tracks whether a purchase is active across Buy page and view model instances.
/// </summary>
public sealed class PurchaseInFlightGate
{
    private int _isInFlight;

    /// <summary>
    /// Gets a value indicating whether a purchase is active.
    /// </summary>
    public bool IsInFlight => Volatile.Read(ref _isInFlight) != 0;

    /// <summary>
    /// Attempts to mark a purchase as active.
    /// </summary>
    /// <returns><see langword="true"/> if the gate was entered; otherwise, <see langword="false"/>.</returns>
    public bool TryEnter() => Interlocked.CompareExchange(ref _isInFlight, 1, 0) == 0;

    /// <summary>
    /// Marks the purchase as complete and releases the gate.
    /// </summary>
    public void Exit() => Interlocked.Exchange(ref _isInFlight, 0);
}
