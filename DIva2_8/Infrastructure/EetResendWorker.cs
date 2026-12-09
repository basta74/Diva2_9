using Diva2.Core.Main.Eet;
using Diva2.Services.Managers.Eet;
using Microsoft.EntityFrameworkCore;

namespace Diva2Web.Infrastructure;

/// <summary>
/// Znovu odesílá tržby EET, které se při platbě neodeslaly (výpadek spojení, dočasná chyba).
/// Zákon: bezodkladně po obnovení spojení, nejpozději do 48 hodin.
/// </summary>
public sealed class EetResendWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly IConfiguration configuration;
    private readonly EetNastaveniStore store;
    private readonly ILogger<EetResendWorker> logger;

    public EetResendWorker(IConfiguration configuration, EetNastaveniStore store, ILogger<EetResendWorker> logger)
    {
        this.configuration = configuration;
        this.store = store;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            foreach (var tenant in TenantDatabaseContextFactory.GetUniqueDatabases(configuration))
            {
                try { await ResendTenantAsync(tenant, stoppingToken); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "EET resend failed for database {Database}.", tenant.db);
                }
            }
            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task ResendTenantAsync(Diva2.Core.Main.Domains.SubDomain tenant, CancellationToken cancellationToken)
    {
        var n = store.Load(tenant.db);
        if (n == null || !n.Zapnuto)
        {
            return;
        }

        await using var db = TenantDatabaseContextFactory.Create(tenant);
        var limit = DateTime.Now - Interval;
        var pending = await db.Set<EetTrzba>()
            .Where(x => x.Stav == EetStav.Ceka && (x.LastAttemptAt == null || x.LastAttemptAt < limit))
            .OrderBy(x => x.CreatedAt).Take(20).ToListAsync(cancellationToken);
        if (pending.Count == 0)
        {
            return;
        }

        var cert = store.LoadCertifikat(tenant.db, n);
        foreach (var t in pending)
        {
            // trzba patri do prostredi, ve kterem vznikla
            await EetOdesilac.OdeslatAsync(t, cert, t.Prostredi == "produkce", Timeout, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            if (t.Stav == EetStav.Ceka)
            {
                // spojeni stale nefunguje - zbytek az priste
                break;
            }
        }
    }
}
