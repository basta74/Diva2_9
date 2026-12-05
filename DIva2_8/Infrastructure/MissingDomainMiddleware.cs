using Diva2.Data.Infrastructure;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Diva2Web.Infrastructure
{
    public class MissingDomainMiddleware
    {
        private readonly RequestDelegate next;

        public MissingDomainMiddleware(RequestDelegate next)
        {
            this.next = next;
        }

        public async Task Invoke(HttpContext httpContext, IDomainService domainService)
        {
            if (domainService.Domain == null)
            {
                if (IsCatalogRequest(httpContext))
                {
                    await next.Invoke(httpContext);
                    return;
                }

                // neznámá subdoména: tichá 404, nic nelogovat a nesahat do DB
                httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            await next.Invoke(httpContext);
        }

        // api.diva2.cz neni provozovatel: smi jen verejny katalog provozovatelu (bez DB), vse ostatni ticha 404
        private static bool IsCatalogRequest(HttpContext httpContext)
        {
            return httpContext.Request.Host.Host.Equals("api.diva2.cz", StringComparison.OrdinalIgnoreCase)
                && httpContext.Request.Path.StartsWithSegments("/api/v1/tenants");
        }
    }
}
