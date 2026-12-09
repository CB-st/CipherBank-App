// <copyright file="PurchaseInFlightGateTests.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using CipherBank.Presentation.Purchasing;
using FluentAssertions;
using Xunit;

namespace CipherBank_app.Tests.Purchasing;

/// <summary>
/// Regression tests for the app-scoped purchase in-flight gate.
/// </summary>
public class PurchaseInFlightGateTests
{
    [Fact]
    public void TryEnter_WhenAlreadyInFlight_IsRefused()
    {
        PurchaseInFlightGate gate = new();

        gate.TryEnter().Should().BeTrue();
        gate.TryEnter().Should().BeFalse();
    }

    [Fact]
    public void Exit_AllowsAnotherEntry()
    {
        PurchaseInFlightGate gate = new();
        gate.TryEnter().Should().BeTrue();

        gate.Exit();

        gate.TryEnter().Should().BeTrue();
    }

    [Fact]
    public void IsInFlight_TracksGateState()
    {
        PurchaseInFlightGate gate = new();

        gate.IsInFlight.Should().BeFalse();
        gate.TryEnter().Should().BeTrue();
        gate.IsInFlight.Should().BeTrue();
        gate.Exit();
        gate.IsInFlight.Should().BeFalse();
    }

    [Fact]
    public async Task TryEnter_ConcurrentAttempts_ExactlyOneSucceeds()
    {
        PurchaseInFlightGate gate = new();
        const int attemptCount = 128;

        bool[] results = await Task.WhenAll(
            Enumerable.Range(0, attemptCount)
                .Select(_ => Task.Run(() => gate.TryEnter())));

        results.Count(static result => result).Should().Be(1);
        gate.IsInFlight.Should().BeTrue();
    }
}
