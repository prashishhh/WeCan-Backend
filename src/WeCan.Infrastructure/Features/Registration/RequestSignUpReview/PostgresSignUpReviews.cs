using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NpgsqlTypes;
using WeCan.Application.Features.Registration;
using WeCan.Application.Features.Registration.RequestSignUpReview;
using WeCan.Domain.Features.Moderation;
using WeCan.Domain.Features.Registration;
using WeCan.Infrastructure.Features.Moderation.BanRecords;

namespace WeCan.Infrastructure.Features.Registration.RequestSignUpReview;

/// <summary>Requests for a review of a stopped sign-up, on the account-creation role.</summary>
/// <remarks>The role can add a request through a function. It cannot read one, or anything about the ban.</remarks>
internal sealed class PostgresSignUpReviews(
    [FromKeyedServices(DependencyInjection.AccountsDatabase)] NpgsqlDataSource dataSource, BanCodes codes,
    TimeProvider clock) : ISignUpReviews
{
    public async Task<RequestSignUpReviewResult> AskAsync(RegistrationAccess access, AppealText explanation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(explanation);
        var now = clock.GetUtcNow();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        (short[] Kinds, byte[][] Codes) contacts;
        await using (var draft = new NpgsqlCommand($"""
            SELECT p.method, coalesce(p.destination, p.provider_email), p.provider_key
            {PostgresRegistrationTokens.LiveCredential} AND p.id = @draft AND t.id = @token
            """, connection))
        {
            draft.Add("draft", NpgsqlDbType.Uuid, access.DraftId);
            draft.Add("token", NpgsqlDbType.Uuid, access.TokenId);
            draft.Add("now", NpgsqlDbType.TimestampTz, now);
            await using var reader = await draft.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
            {
                return new RequestSignUpReviewResult.VerificationRequired();
            }

            if (!codes.IsOn)
            {
                return new RequestSignUpReviewResult.NotNeeded();
            }

            contacts = codes.OfSignUp((RegistrationMethod)reader.GetInt16(0),
                await reader.IsDBNullAsync(1, cancellationToken) ? null : reader.GetString(1),
                await reader.IsDBNullAsync(2, cancellationToken) ? null : reader.GetString(2));
        }

        await using var command = new NpgsqlCommand(
            "SELECT wecan.ask_sign_up_review(@id, @kinds, @codes, @words, @now, @refused)", connection);
        BanMatchSql.AddCodes(command, contacts, now);
        command.Add("id", NpgsqlDbType.Uuid, Guid.CreateVersion7());
        command.Add("words", NpgsqlDbType.Text, explanation.Value);
        return (SignUpReviewState)(short)(await command.ExecuteScalarAsync(cancellationToken))! switch
        {
            SignUpReviewState.None => new RequestSignUpReviewResult.NotNeeded(),
            SignUpReviewState.Waiting => new RequestSignUpReviewResult.Waiting(),
            SignUpReviewState.Refused => new RequestSignUpReviewResult.Refused(),
            _ => throw new InvalidOperationException("Unexpected review state.")
        };
    }
}
