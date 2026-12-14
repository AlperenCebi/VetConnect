using System.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using VetConnect.Web.Data;

namespace VetConnect.Web.Services;

// SQLite üzerinde yazma işlemlerini BEGIN IMMEDIATE kilidi, PRAGMA busy_timeout ve
// sınırlı yeniden deneme (retry) ile güvenli biçimde yürütür. Geçici kilit çakışmalarının
// (SQLITE_BUSY / SQLITE_LOCKED) kontrolsüz HTTP 500 hatasına dönüşmesini önler ve
// tutarlı 409 Conflict (ServiceStatusCode.Conflict) sonucu üretir.
public static class SqliteWriteTransactionHelper
{
    private const int DefaultMaxAttempts = 5;
    private const int DefaultBaseDelayMs = 25;
    private const int DefaultBusyTimeoutMs = 5000;

    private const string BusyErrorMessage =
        "Sistemde aynı anda yoğun işlem gerçekleşiyor. Lütfen birkaç saniye sonra tekrar deneyin.";

    public static async Task<ServiceResult> ExecuteAsync(
        ApplicationDbContext dbContext,
        Func<CancellationToken, Task<ServiceResult>> operation,
        CancellationToken cancellationToken = default,
        int busyTimeoutMs = DefaultBusyTimeoutMs,
        int maxAttempts = DefaultMaxAttempts)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var connection = dbContext.Database.GetDbConnection();
            var openedHere = connection.State != ConnectionState.Open;

            try
            {
                if (openedHere)
                {
                    await connection.OpenAsync(cancellationToken);
                }

                if (connection is SqliteConnection sqliteConnection)
                {
                    var effectiveTimeoutMs = ResolveEffectiveBusyTimeoutMs(sqliteConnection, busyTimeoutMs);
                    await using (var pragmaCmd = sqliteConnection.CreateCommand())
                    {
                        pragmaCmd.CommandText = $"PRAGMA busy_timeout = {effectiveTimeoutMs};";
                        await pragmaCmd.ExecuteNonQueryAsync(cancellationToken);
                    }

                    // deferred: false => BEGIN IMMEDIATE. Yazma kilidini doğrulama SELECT
                    // sorgularından önce alarak SQLite lock-upgrade çakışmalarını engeller.
                    await using var sqliteTransaction = sqliteConnection.BeginTransaction(
                        IsolationLevel.Serializable,
                        deferred: false);

                    await dbContext.Database.UseTransactionAsync(sqliteTransaction, cancellationToken);

                    try
                    {
                        var result = await operation(cancellationToken);
                        if (result.Succeeded)
                        {
                            await sqliteTransaction.CommitAsync(cancellationToken);
                        }
                        else
                        {
                            await sqliteTransaction.RollbackAsync(cancellationToken);
                        }

                        return result;
                    }
                    catch
                    {
                        await sqliteTransaction.RollbackAsync(cancellationToken);
                        throw;
                    }
                    finally
                    {
                        await dbContext.Database.UseTransactionAsync(null, cancellationToken);
                    }
                }

                await using var tx = await dbContext.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

                var nonSqliteResult = await operation(cancellationToken);
                if (nonSqliteResult.Succeeded)
                {
                    await tx.CommitAsync(cancellationToken);
                }
                else
                {
                    await tx.RollbackAsync(cancellationToken);
                }

                return nonSqliteResult;
            }
            catch (SqliteException ex) when (IsContention(ex) && attempt < maxAttempts)
            {
                // Başarısız denemedeki kirli EF izleme durumunu temizleyip temiz yeniden deniyoruz.
                dbContext.ChangeTracker.Clear();
                var jitter = Random.Shared.Next(5, DefaultBaseDelayMs + 10);
                await Task.Delay(DefaultBaseDelayMs * attempt + jitter, cancellationToken);
            }
            catch (SqliteException ex) when (IsContention(ex))
            {
                dbContext.ChangeTracker.Clear();
                return ServiceResult.Failure(ServiceStatusCode.Conflict, BusyErrorMessage);
            }
            finally
            {
                if (openedHere && connection.State == ConnectionState.Open)
                {
                    await connection.CloseAsync();
                }
            }
        }

        return ServiceResult.Failure(ServiceStatusCode.Conflict, BusyErrorMessage);
    }

    public static ServiceResult Execute(
        ApplicationDbContext dbContext,
        Func<ServiceResult> operation,
        int busyTimeoutMs = DefaultBusyTimeoutMs,
        int maxAttempts = DefaultMaxAttempts)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var connection = dbContext.Database.GetDbConnection();
            var openedHere = connection.State != ConnectionState.Open;

            try
            {
                if (openedHere)
                {
                    connection.Open();
                }

                if (connection is SqliteConnection sqliteConnection)
                {
                    var effectiveTimeoutMs = ResolveEffectiveBusyTimeoutMs(sqliteConnection, busyTimeoutMs);
                    using (var pragmaCmd = sqliteConnection.CreateCommand())
                    {
                        pragmaCmd.CommandText = $"PRAGMA busy_timeout = {effectiveTimeoutMs};";
                        pragmaCmd.ExecuteNonQuery();
                    }

                    using var sqliteTransaction = sqliteConnection.BeginTransaction(
                        IsolationLevel.Serializable,
                        deferred: false);

                    dbContext.Database.UseTransaction(sqliteTransaction);

                    try
                    {
                        var result = operation();
                        if (result.Succeeded)
                        {
                            sqliteTransaction.Commit();
                        }
                        else
                        {
                            sqliteTransaction.Rollback();
                        }

                        return result;
                    }
                    catch
                    {
                        sqliteTransaction.Rollback();
                        throw;
                    }
                    finally
                    {
                        dbContext.Database.UseTransaction(null);
                    }
                }

                using var tx = dbContext.Database.BeginTransaction(IsolationLevel.Serializable);
                var nonSqliteResult = operation();
                if (nonSqliteResult.Succeeded)
                {
                    tx.Commit();
                }
                else
                {
                    tx.Rollback();
                }

                return nonSqliteResult;
            }
            catch (SqliteException ex) when (IsContention(ex) && attempt < maxAttempts)
            {
                dbContext.ChangeTracker.Clear();
                var jitter = Random.Shared.Next(5, DefaultBaseDelayMs + 10);
                Thread.Sleep(DefaultBaseDelayMs * attempt + jitter);
            }
            catch (SqliteException ex) when (IsContention(ex))
            {
                dbContext.ChangeTracker.Clear();
                return ServiceResult.Failure(ServiceStatusCode.Conflict, BusyErrorMessage);
            }
            finally
            {
                if (openedHere && connection.State == ConnectionState.Open)
                {
                    connection.Close();
                }
            }
        }

        return ServiceResult.Failure(ServiceStatusCode.Conflict, BusyErrorMessage);
    }

    private static int ResolveEffectiveBusyTimeoutMs(SqliteConnection connection, int requestedTimeoutMs)
    {
        if (connection.DefaultTimeout > 0)
        {
            return Math.Min(requestedTimeoutMs, connection.DefaultTimeout * 1000);
        }

        return requestedTimeoutMs;
    }

    private static bool IsContention(SqliteException ex) =>
        ex.SqliteErrorCode is 5 or 6; // SQLITE_BUSY (5) veya SQLITE_LOCKED (6)
}
