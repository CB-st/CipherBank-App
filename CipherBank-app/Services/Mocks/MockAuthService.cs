// <copyright file="MockAuthService.cs" company="CipherBank">
// Copyright (c) CipherBank. Licensed under the BSD 3-Clause License.
// </copyright>

using System.Security.Cryptography;
using System.Text;
using CipherBank_app.Configuration;
using CipherBank_app.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CipherBank_app.Services.Mocks;

/// <summary>
/// Mock implementation of IAuthService for development and testing.
/// Provides simulated authentication without making actual API calls.
/// </summary>
public sealed partial class MockAuthService : IAuthService
{
    // Simulated latency range in milliseconds
    private const int MinLatencyMs = 200;
    private const int MaxLatencyMs = 600;

    private const string TestUsername = "testuser";
    private const string TestPassword = "password123";

    private readonly ILogger<MockAuthService> _logger;
    private readonly AuthSessionGuard _sessionGuard;
    private readonly bool _enabled;

    private AuthToken? _currentToken;

    public MockAuthService(
        ILogger<MockAuthService> logger,
        IOptions<HostBehaviorOptions> hostBehavior,
        AuthSessionGuard sessionGuard)
    {
        _logger = logger;
        _enabled = hostBehavior.Value.UseMockServices;
        _sessionGuard = sessionGuard;
        LogMockAuthServiceInitialized(_logger);
    }

    public async Task<AuthToken> LoginAsync(string user, string password, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        LogAttemptingLogin(_logger);
        int generation = await _sessionGuard.CaptureAsync(cancellationToken);
        await SimulateNetworkDelayAsync(cancellationToken);

        bool isValidCredentials = _enabled
            && user.Equals(TestUsername, StringComparison.OrdinalIgnoreCase)
            && password == TestPassword;
        if (!_enabled)
        {
            LogMockAuthServiceInProduction(_logger);
        }

        if (!isValidCredentials)
        {
            LogLoginFailed(_logger, user);
            throw new UnauthorizedAccessException("Invalid username or password");
        }

        AuthToken created = new(
            GenerateJwtToken(user),
            GenerateRefreshToken(),
            DateTimeOffset.UtcNow.AddHours(1));
        await StoreTokenAsync(generation, created, cancellationToken);

        LogLoginSucceeded(_logger, user, created.ExpiresUtc);

        return created;
    }

    public async Task<AuthToken> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(refreshToken);

        LogRefreshingToken(_logger);
        int generation = await _sessionGuard.CaptureAsync(cancellationToken);
        await SimulateNetworkDelayAsync(cancellationToken);

        AuthToken created = new(
            GenerateJwtToken("refreshed_user"),
            GenerateRefreshToken(),
            DateTimeOffset.UtcNow.AddHours(1));
        bool stored = await _sessionGuard.TryPersistAsync(
            generation,
            () =>
            {
                if (_currentToken == null || _currentToken.RefreshToken != refreshToken)
                {
                    LogRefreshTokenInvalid(_logger);
                    throw new UnauthorizedAccessException("Invalid refresh token");
                }

                _currentToken = created;
                return Task.CompletedTask;
            },
            cancellationToken: cancellationToken);

        if (!stored)
        {
            throw new InvalidOperationException("Session ended before the token could be stored");
        }

        LogTokenRefreshedSuccessfully(_logger, created.ExpiresUtc);

        return created;
    }

    public Task<AuthToken?> GetStoredTokenAsync()
    {
        LogGettingStoredToken(_logger, _currentToken != null);
        return Task.FromResult(_currentToken);
    }

    public Task<bool> IsTokenExpiredAsync()
    {
        if (_currentToken == null)
        {
            LogNoTokenStoredConsideringExpired(_logger);
            return Task.FromResult(true);
        }

        bool isExpired = _currentToken.ExpiresUtc <= DateTimeOffset.UtcNow.AddMinutes(5);
        LogTokenExpirationCheck(_logger, isExpired, _currentToken.ExpiresUtc);
        return Task.FromResult(isExpired);
    }

    public Task<int> CaptureSessionAsync() => _sessionGuard.CaptureAsync();

    public async Task LogoutAsync()
    {
        await LogoutAsync(await CaptureSessionAsync());
    }

    public async Task<bool> LogoutAsync(int capturedGeneration)
    {
        await RevokeTokenAsync();
        bool cleared = await _sessionGuard.InvalidateAndClearAsync(
            () =>
            {
                _currentToken = null;
                return Task.CompletedTask;
            },
            capturedGeneration: capturedGeneration);
        LogUserLoggedOut(_logger);
        return cleared;
    }

    public async Task<bool> RevokeTokenAsync(CancellationToken cancellationToken = default)
    {
        await SimulateNetworkDelayAsync(cancellationToken);

        if (_currentToken == null)
        {
            LogNoTokenToRevoke(_logger);
            return true;
        }

        LogTokenRevoked(_logger);
        return true;
    }

    private static string GenerateJwtToken(string username)
    {
        // Generate a mock JWT-like token (not a real JWT, just for testing)
        string header = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            "{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        string payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(
            $"{{\"sub\":\"{username}\",\"iat\":{DateTimeOffset.UtcNow.ToUnixTimeSeconds()},\"exp\":{DateTimeOffset.UtcNow.AddHours(1).ToUnixTimeSeconds()}}}"));
        string signature = Convert.ToBase64String(Guid.NewGuid().ToByteArray());

        return $"{header}.{payload}.{signature}";
    }

    private static string GenerateRefreshToken()
    {
        byte[] bytes = new byte[32];
        RandomNumberGenerator.Fill(bytes);
        return Convert.ToBase64String(bytes);
    }

    private static async Task SimulateNetworkDelayAsync(CancellationToken cancellationToken)
    {
        int delay = RandomNumberGenerator.GetInt32(MinLatencyMs, MaxLatencyMs);
        await Task.Delay(delay, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "MockAuthService initialized")]
    private static partial void LogMockAuthServiceInitialized(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Attempting login (mock)")]
    private static partial void LogAttemptingLogin(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "MockAuthService should not be used in production builds")]
    private static partial void LogMockAuthServiceInProduction(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Login failed for user {Username}: Invalid credentials")]
    private static partial void LogLoginFailed(ILogger logger, string username);

    [LoggerMessage(Level = LogLevel.Information, Message = "User {Username} logged in successfully. Token expires at {ExpiresUtc}")]
    private static partial void LogLoginSucceeded(ILogger logger, string username, DateTimeOffset expiresUtc);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Refreshing token (mock)")]
    private static partial void LogRefreshingToken(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Token refresh failed: Invalid refresh token")]
    private static partial void LogRefreshTokenInvalid(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Token refreshed successfully. New token expires at {ExpiresUtc}")]
    private static partial void LogTokenRefreshedSuccessfully(ILogger logger, DateTimeOffset expiresUtc);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Getting stored token (mock): {HasToken}")]
    private static partial void LogGettingStoredToken(ILogger logger, bool hasToken);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No token stored, considering expired")]
    private static partial void LogNoTokenStoredConsideringExpired(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Token expiration check: IsExpired={IsExpired}, ExpiresUtc={ExpiresUtc}")]
    private static partial void LogTokenExpirationCheck(ILogger logger, bool isExpired, DateTimeOffset expiresUtc);

    [LoggerMessage(Level = LogLevel.Information, Message = "User logged out (mock)")]
    private static partial void LogUserLoggedOut(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No token to revoke (mock)")]
    private static partial void LogNoTokenToRevoke(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Token revoked (mock)")]
    private static partial void LogTokenRevoked(ILogger logger);

    private async Task StoreTokenAsync(int generation, AuthToken created, CancellationToken cancellationToken)
    {
        bool stored = await _sessionGuard.TryPersistAsync(
            generation,
            () =>
            {
                _currentToken = created;
                return Task.CompletedTask;
            },
            startsSession: true,
            cancellationToken: cancellationToken);

        if (!stored)
        {
            throw new InvalidOperationException("Session ended before the token could be stored");
        }
    }
}
