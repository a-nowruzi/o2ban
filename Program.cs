using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using O2Ban.ValidationWorkspace.Data;
using O2Ban.ValidationWorkspace.Models;
using O2Ban.ValidationWorkspace.Api;
using O2Ban.ValidationWorkspace.Services;

var builder = WebApplication.CreateBuilder(args);
var matchingOptions = builder.Configuration.GetSection("MatchingEngine").Get<MatchingOptions>() ?? new MatchingOptions();
if (matchingOptions.Weights.Count == 0 || matchingOptions.Weights.Values.Any(x => x < 0 || x > 100) || matchingOptions.Weights.Values.All(x => x == 0) ||
    matchingOptions.MinimumScore is < 0 or > 100 || matchingOptions.MinimumTechnicalScore is < 0 or > 100 ||
    matchingOptions.MinimumPaymentCompatibilityScore is < 0 or > 100 || matchingOptions.MaximumCapacityAgeDays is < 1 or > 3650 ||
    matchingOptions.MaximumPriceAgeDays is < 1 or > 3650 || matchingOptions.MinimumPriceSampleCount is < 1 or > 1000 ||
    matchingOptions.MinimumReliabilitySampleCount is < 1 or > 1000)
    throw new InvalidOperationException("آستانه‌ها و وزن‌های MatchingEngine در appsettings.json باید در محدودهٔ معتبر باشند.");
var databaseProvider = builder.Configuration["DatabaseProvider"] ?? "MariaDb";
builder.Services.AddDbContext<AppDb>(options =>
{
    if (databaseProvider.Equals("MariaDb", StringComparison.OrdinalIgnoreCase) || databaseProvider.Equals("MySql", StringComparison.OrdinalIgnoreCase))
    {
        var connectionString = builder.Configuration.GetConnectionString("MariaDb")
            ?? throw new InvalidOperationException("ConnectionStrings:MariaDb تنظیم نشده است.");
        options.UseMySql(connectionString, new MariaDbServerVersion(new Version(11, 4, 0)),
            mysql => mysql.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null));
    }
    else
    {
        throw new InvalidOperationException("فقط MariaDB برای این نسخه پشتیبانی و آزمون می‌شود.");
    }
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "O2Ban.Validation.Auth"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict;
    o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    o.LoginPath = "/"; o.ExpireTimeSpan = TimeSpan.FromHours(8); o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddAuthorization();
var app = builder.Build();

app.Use(async (context, next) =>
{
    try { await next(); }
    catch (DbUpdateException ex)
    {
        app.Logger.LogError(ex, "Database write failed for {Path}", context.Request.Path);
        if (!context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new { message = "ذخیره اطلاعات انجام نشد. احتمالاً اطلاعات تکراری یا ناسازگار است؛ مقادیر ورودی را بررسی کنید." });
        }
    }
    catch (Exception ex)
    {
        var traceId = context.TraceIdentifier;
        app.Logger.LogError(ex, "Unhandled request error {TraceId} for {Path}", traceId, context.Request.Path);
        if (!context.Response.HasStarted)
        {
            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new { message = "خطای داخلی رخ داد. شناسهٔ پیگیری را به مدیر سامانه بدهید.", traceId });
        }
    }
});

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDb>();
    await db.Database.EnsureCreatedAsync();
    await V05SchemaInitializer.EnsureAsync(db);
    await V06SchemaInitializer.EnsureAsync(db);
    await V07SchemaInitializer.EnsureAsync(db);
    await V08SchemaInitializer.EnsureAsync(db);
    // Additive, idempotent lookup-table upgrade for databases created by v0.2/v0.3.
    await db.Database.ExecuteSqlRawAsync(@"CREATE TABLE IF NOT EXISTS `LookupOptions` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Group` varchar(60) NOT NULL,
        `Value` varchar(120) NOT NULL,
        `SortOrder` int NOT NULL DEFAULT 0,
        `IsActive` tinyint(1) NOT NULL DEFAULT 1,
        PRIMARY KEY (`Id`),
        UNIQUE KEY `IX_LookupOptions_Group_Value` (`Group`, `Value`)
    ) CHARACTER SET=utf8mb4 COLLATE=utf8mb4_unicode_ci;");
    await LookupSeeder.SeedAsync(db);
    if (builder.Configuration.GetValue("DemoData:Enabled", false))
        await DemoSeeder.SeedAsync(db);
    // Run again after demo seeding so newly created pilot users receive their default organization membership,
    // and so newly seeded legacy Evidence rows are imported once into the v0.5 claim model.
    await V05SchemaInitializer.EnsureAsync(db);
    await V06SchemaInitializer.EnsureAsync(db);
    await V07SchemaInitializer.EnsureAsync(db);
    await V08SchemaInitializer.EnsureAsync(db);
}
if (!app.Environment.IsDevelopment()) { app.UseHsts(); }
// TLS is terminated by the Linux host's reverse proxy; the container serves private HTTP internally.
app.UseDefaultFiles(); app.UseStaticFiles(); app.UseAuthentication(); app.UseAuthorization();

app.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
app.MapGet("/health/ready", async (AppDb db) =>
{
    var canConnect = await db.Database.CanConnectAsync();
    if (!canConnect) return (IResult)Results.StatusCode(503);
    var lookupCount = await db.LookupOptions.CountAsync(x => x.IsActive);
    var schemaReady = await db.Database.SqlQueryRaw<long>("SELECT COUNT(*) AS `Value` FROM `SchemaVersions` WHERE `Version`={0}", V08SchemaInitializer.Version).SingleAsync() == 1L;
    if (!schemaReady) return (IResult)Results.Problem("ارتقای ساختار دیتابیس نسخه ۰.۸.۰ کامل نشده است.", statusCode: 503);
    if (lookupCount < 49) return (IResult)Results.Problem("اطلاعات پایه کامل نیست.", statusCode: 503);
    return (IResult)Results.Ok(new { status = "ready", database = "MariaDB", schemaVersion = V08SchemaInitializer.Version, activeLookupOptions = lookupCount });
});

app.MapPost("/api/auth/login", async (LoginRequest req, HttpContext ctx, AppDb db) => {
    var user = await db.Users.FirstOrDefaultAsync(x => x.Username == req.Username && x.IsActive);
    if (user is null || !PasswordUtil.Verify(req.Password, user.PasswordHash)) return (IResult)Results.Unauthorized();
    var membership = await db.UserOrganizationMemberships.Where(x => x.UserId == user.Id && x.IsActive && x.IsDefault)
        .Join(db.Organizations.Where(x => x.IsActive), x => x.OrganizationId, x => x.Id,
            (x, organization) => new { organization.Id, organization.Name, x.RoleCode }).FirstOrDefaultAsync();
    if (membership is null) return (IResult)Results.Forbid();
    var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, user.Id.ToString()), new(ClaimTypes.Name, user.FullName), new(ClaimTypes.Role, user.Role), new("orgRole", OrganizationAccess.NormalizeRoleCode(membership.RoleCode)), new("org", membership.Name), new("orgId", membership.Id.ToString()) };
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)), new AuthenticationProperties { IsPersistent = req.RememberMe });
    return (IResult)Results.Ok(new { name = user.FullName, role = user.Role, orgRole = OrganizationAccess.NormalizeRoleCode(membership.RoleCode), organization = membership.Name, organizationId = membership.Id, demoDataEnabled = builder.Configuration.GetValue("DemoData:Enabled", false) });
});
app.MapPost("/api/auth/logout", async (HttpContext ctx) => { await ctx.SignOutAsync(); return Results.Ok(); });
app.MapPost("/api/auth/change-password", async (ChangePasswordRequest req, ClaimsPrincipal principal, AppDb db) => {
    var idText = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    if (!int.TryParse(idText, out var id)) return (IResult)Results.Unauthorized();
    var user = await db.Users.FindAsync(id);
    if (user is null || !PasswordUtil.Verify(req.CurrentPassword, user.PasswordHash)) return (IResult)Results.BadRequest(new { message = "رمز فعلی صحیح نیست." });
    if (string.IsNullOrWhiteSpace(req.NewPassword) || req.NewPassword.Length < 12) return (IResult)Results.BadRequest(new { message = "رمز جدید باید حداقل ۱۲ کاراکتر داشته باشد." });
    user.PasswordHash = PasswordUtil.Hash(req.NewPassword); await db.SaveChangesAsync(); return (IResult)Results.Ok(new { message = "رمز عبور تغییر کرد." });
}).RequireAuthorization();
app.MapGet("/api/auth/me", async (ClaimsPrincipal p, AppDb db) =>
{
    var userIdText = p.FindFirst(ClaimTypes.NameIdentifier)?.Value;
    var organizationIdText = p.FindFirst("orgId")?.Value;
    var orgRole = p.FindFirst("orgRole")?.Value;
    if (int.TryParse(userIdText, out var userId) && int.TryParse(organizationIdText, out var organizationId))
    {
        var storedRole = await db.UserOrganizationMemberships.Where(x => x.UserId == userId && x.OrganizationId == organizationId && x.IsActive)
            .Select(x => x.RoleCode).SingleOrDefaultAsync();
        if (storedRole is not null) orgRole = OrganizationAccess.NormalizeRoleCode(storedRole);
    }
    return (IResult)Results.Ok(new { name = p.Identity?.Name, role = p.FindFirst(ClaimTypes.Role)?.Value, orgRole,
        organization = p.FindFirst("org")?.Value, organizationId = organizationIdText,
        demoDataEnabled = builder.Configuration.GetValue("DemoData:Enabled", false) });
}).RequireAuthorization();

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/lookups", async (AppDb db) =>
{
    var rows = await db.LookupOptions.Where(x => x.IsActive)
        .OrderBy(x => x.Group).ThenBy(x => x.SortOrder).ToListAsync();
    return Results.Ok(rows.GroupBy(x => x.Group)
        .ToDictionary(g => g.Key, g => g.Select(x => x.Value).ToArray()));
});
api.MapGet("/dashboard", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    return (IResult)Results.Ok(new {
        companies = await db.Companies.CountAsync(), suppliers = await db.Suppliers.CountAsync(), products = await db.Products.CountAsync(),
        requirements = await db.Requirements.CountAsync(x => x.OrganizationId == organizationId),
        openRfqs = await db.Rfqs.CountAsync(x => x.OrganizationId == organizationId && x.Status != "بسته"),
        offers = await db.Offers.CountAsync(x => x.OrganizationId == organizationId),
        feedback = await db.Feedback.CountAsync(x => x.OrganizationId == organizationId),
        recentRequirements = await db.Requirements.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).Take(5).Select(x => new { x.Id, x.Title, x.Category, x.Status, x.CreatedAt }).ToListAsync(),
        recentRfqs = await db.Rfqs.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).Take(5).Select(x => new { x.Id, x.Code, x.Title, x.Status, x.Deadline }).ToListAsync()
    });
});

api.MapGet("/companies", async (AppDb db) => Results.Ok(await db.Companies.OrderBy(x => x.Name).ToListAsync()));
api.MapPost("/companies", async (Company x, ClaimsPrincipal principal, AppDb db) => { if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid(); x.Id = 0; x.CreatedAt = DateTime.UtcNow; db.Companies.Add(x); await db.SaveChangesAsync(); return Results.Created($"/api/companies/{x.Id}", x); });
api.MapGet("/suppliers", async (AppDb db) => Results.Ok(await db.Suppliers.OrderBy(x => x.Name).ToListAsync()));
api.MapPost("/suppliers", async (Supplier x, ClaimsPrincipal principal, AppDb db) =>
{
    if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    x.Id = 0;
    x.Name = x.Name?.Trim() ?? "";
    x.NationalId = string.IsNullOrWhiteSpace(x.NationalId) ? null : x.NationalId.Trim();
    x.City = x.City?.Trim() ?? "";
    x.ContactName = x.ContactName?.Trim() ?? "";
    x.Phone = x.Phone?.Trim() ?? "";
    x.Capabilities = x.Capabilities?.Trim() ?? "";
    x.Products = x.Products?.Trim() ?? "";
    x.PaymentTerms = x.PaymentTerms?.Trim() ?? "";
    x.Notes = x.Notes?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(x.Name)) return Results.BadRequest(new { message = "نام شرکت تأمین‌کننده الزامی است." });
    if (x.Name.Length > 180) return Results.BadRequest(new { message = "نام شرکت حداکثر ۱۸۰ نویسه می‌تواند باشد." });
    if (x.Phone.Length > 40) return Results.BadRequest(new { message = "شماره تماس حداکثر ۴۰ نویسه می‌تواند باشد." });
    if (string.IsNullOrWhiteSpace(x.Capabilities)) return Results.BadRequest(new { message = "ثبت حداقل یک توانمندی الزامی است." });
    if (x.Capabilities.Length > 2000) return Results.BadRequest(new { message = "شرح توانمندی‌ها بیش از حد مجاز است." });
    if (x.NationalId is not null && (x.NationalId.Length != 11 || !x.NationalId.All(char.IsDigit)))
        return Results.BadRequest(new { message = "شناسه ملی باید دقیقاً ۱۱ رقم باشد یا خالی بماند." });
    if (x.LeadTimeDays < 0) return Results.BadRequest(new { message = "زمان تحویل نمی‌تواند منفی باشد." });
    var allowedEvidence = await db.LookupOptions.Where(o => o.Group == "evidence-status" && o.IsActive).Select(o => o.Value).ToListAsync();
    if (!allowedEvidence.Contains(x.EvidenceStatus)) return Results.BadRequest(new { message = "وضعیت شواهد انتخاب‌شده معتبر نیست." });
    if (x.NationalId is not null && await db.Suppliers.AnyAsync(s => s.NationalId == x.NationalId))
        return Results.Conflict(new { message = "تأمین‌کننده‌ای با این شناسه ملی قبلاً ثبت شده است." });
    x.CreatedAt = DateTime.UtcNow;
    db.Suppliers.Add(x);
    await db.SaveChangesAsync();
    return Results.Created($"/api/suppliers/{x.Id}", x);
});
api.MapGet("/products", async (AppDb db) => Results.Ok(await db.Products.OrderBy(x => x.Name).ToListAsync()));
api.MapPost("/products", async (Product x, ClaimsPrincipal principal, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    x.Id = 0; x.Code = x.Code?.Trim() ?? ""; x.Name = x.Name?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(x.Code) || string.IsNullOrWhiteSpace(x.Name)) return (IResult)Results.BadRequest(new { message = "کد و نام کالا الزامی است." });
    if (x.Code.Length > 60 || x.Name.Length > 180) return (IResult)Results.BadRequest(new { message = "طول کد یا نام کالا بیش از حد مجاز است." });
    if (string.IsNullOrWhiteSpace(x.Category) || !await db.LookupOptions.AnyAsync(o => o.Group == "product-category" && o.Value == x.Category && o.IsActive))
        return (IResult)Results.BadRequest(new { message = "گروه کالایی باید از فهرست اطلاعات پایه انتخاب شود." });
    if (string.IsNullOrWhiteSpace(x.Unit) || !await db.LookupOptions.AnyAsync(o => o.Group == "unit" && o.Value == x.Unit && o.IsActive))
        return (IResult)Results.BadRequest(new { message = "واحد اندازه‌گیری باید از فهرست اطلاعات پایه انتخاب شود." });
    if (await db.Products.AnyAsync(p => p.Code == x.Code)) return (IResult)Results.Conflict(new { message = "کالایی با این کد قبلاً ثبت شده است." });
    db.Products.Add(x); await db.SaveChangesAsync(); return (IResult)Results.Created($"/api/products/{x.Id}", x);
});
api.MapGet("/requirements", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    return (IResult)Results.Ok(await db.Requirements.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).ToListAsync());
});
api.MapPost("/requirements", async (PurchaseRequirement x, ClaimsPrincipal p, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(p, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(p, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0; x.Title = x.Title?.Trim() ?? ""; x.Brand = x.Brand?.Trim() ?? ""; x.Category = x.Category?.Trim() ?? ""; x.Description = x.Description?.Trim() ?? "";
    if (x.RequestedDate == default) x.RequestedDate = DateTime.UtcNow;
    if (string.IsNullOrWhiteSpace(x.Title) || string.IsNullOrWhiteSpace(x.Category) || string.IsNullOrWhiteSpace(x.Description)) return (IResult)Results.BadRequest(new { message = "عنوان، گروه کالا و شرح فنی درخواست الزامی است." });
    if (x.Quantity <= 0 || x.RequiredWithinDays <= 0) return (IResult)Results.BadRequest(new { message = "مقدار و مهلت تأمین باید بیشتر از صفر باشند." });
    if (x.RequiredDeliveryDate.HasValue && x.RequiredDeliveryDate.Value.Date < x.RequestedDate.Date) return (IResult)Results.BadRequest(new { message = "تاریخ تحویل نمی‌تواند قبل از تاریخ درخواست باشد." });
    if (string.IsNullOrWhiteSpace(x.Unit) || string.IsNullOrWhiteSpace(x.DeliveryLocation)) return (IResult)Results.BadRequest(new { message = "واحد و محل تحویل الزامی است." });
    if (!await db.LookupOptions.AnyAsync(o => o.Group == "product-category" && o.Value == x.Category && o.IsActive))
        return (IResult)Results.BadRequest(new { message = "گروه کالایی انتخاب‌شده معتبر نیست." });
    if (!await db.LookupOptions.AnyAsync(o => o.Group == "unit" && o.Value == x.Unit && o.IsActive))
        return (IResult)Results.BadRequest(new { message = "واحد انتخاب‌شده معتبر نیست." });
    if (!await db.LookupOptions.AnyAsync(o => o.Group == "priority" && o.Value == x.Priority && o.IsActive))
        return (IResult)Results.BadRequest(new { message = "اولویت درخواست معتبر نیست." });
    x.OrganizationId = organizationId.Value; x.CreatedAt = DateTime.UtcNow; x.CreatedBy = p.Identity?.Name ?? "کاربر"; x.Status = "جدید";
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        db.Requirements.Add(x); await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("PurchaseRequirement", x.Id.ToString(), "Created", x.CreatedBy, JsonSerializer.Serialize(new { x.Title, x.Category, x.Quantity, x.Unit }), organizationCode));
        await db.SaveChangesAsync();
    });
    return Results.Created($"/api/requirements/{x.Id}", x);
});
api.MapGet("/matches/{requirementId:int}", async (int requirementId, ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    var r = await db.Requirements.FirstOrDefaultAsync(x => x.Id == requirementId && x.OrganizationId == organizationId);
    if (r is null) return (IResult)Results.NotFound();
    var suppliers = await db.Suppliers.AsNoTracking().ToListAsync();
    var supplierIds = suppliers.Select(x => x.Id).ToArray();
    var productCapabilities = await db.SupplierProductCapabilities.AsNoTracking()
        .Where(x => x.OrganizationId == organizationId && supplierIds.Contains(x.SupplierId)).ToListAsync();
    var productIds = productCapabilities.Select(x => x.ProductId).Distinct().ToArray();
    var products = productIds.Length == 0 ? new Dictionary<int, Product>() : await db.Products.AsNoTracking()
        .Where(x => productIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id);
    var orders = await db.PurchaseOrders.AsNoTracking().Where(x => x.OrganizationId == organizationId).ToListAsync();
    var orderIds = orders.Select(x => x.Id).ToArray();
    var receipts = orderIds.Length == 0 ? new List<DeliveryReceipt>() : await db.DeliveryReceipts.AsNoTracking()
        .Where(x => x.OrganizationId == organizationId && orderIds.Contains(x.PurchaseOrderId)).ToListAsync();
    var invoices = orderIds.Length == 0 ? new List<PurchaseInvoice>() : await db.PurchaseInvoices.AsNoTracking()
        .Where(x => x.OrganizationId == organizationId && orderIds.Contains(x.PurchaseOrderId)).ToListAsync();
    var purchases = await db.PurchaseHistory.AsNoTracking().Where(x => x.OrganizationId == organizationId).ToListAsync();
    var claims = supplierIds.Length == 0 ? new List<EvidenceClaim>() : await db.EvidenceClaims.AsNoTracking()
        .Where(x => x.OrganizationId == organizationId && supplierIds.Contains(x.SupplierId)).ToListAsync();
    var claimIds = claims.Select(x => x.Id).ToArray();
    var storedDocuments = claimIds.Length == 0 ? new Dictionary<int, int>() : await db.EvidenceDocuments.AsNoTracking()
        .Where(x => claimIds.Contains(x.ClaimId) && x.FileContent != null)
        .GroupBy(x => x.ClaimId).Select(x => new { ClaimId = x.Key, Count = x.Count() })
        .ToDictionaryAsync(x => x.ClaimId, x => x.Count);
    var capabilitiesBySupplier = productCapabilities.GroupBy(x => x.SupplierId).ToDictionary(x => x.Key, x => x.ToArray());
    var ordersBySupplier = orders.GroupBy(x => x.SupplierId).ToDictionary(x => x.Key, x => x.ToArray());
    var supplierByOrder = orders.ToDictionary(x => x.Id, x => x.SupplierId);
    var receiptsBySupplier = receipts.Where(x => supplierByOrder.ContainsKey(x.PurchaseOrderId))
        .GroupBy(x => supplierByOrder[x.PurchaseOrderId]).ToDictionary(x => x.Key, x => x.ToArray());
    var invoicesBySupplier = invoices.GroupBy(x => x.SupplierId).ToDictionary(x => x.Key, x => x.ToArray());
    var claimsBySupplier = claims.GroupBy(x => x.SupplierId).ToDictionary(x => x.Key, x => x.ToArray());
    var ranked = suppliers.Select(s => SupplierMatchingEngine.Evaluate(r, s,
            capabilitiesBySupplier.GetValueOrDefault(s.Id, Array.Empty<SupplierProductCapability>()), products,
            ordersBySupplier.GetValueOrDefault(s.Id, Array.Empty<PurchaseOrder>()),
            receiptsBySupplier.GetValueOrDefault(s.Id, Array.Empty<DeliveryReceipt>()),
            invoicesBySupplier.GetValueOrDefault(s.Id, Array.Empty<PurchaseInvoice>()), purchases,
            claimsBySupplier.GetValueOrDefault(s.Id, Array.Empty<EvidenceClaim>()), storedDocuments, matchingOptions, DateTime.UtcNow))
        .OrderByDescending(x => x.Eligible).ThenByDescending(x => x.Score).ThenBy(x => x.Name).Take(50).ToArray();
    return (IResult)Results.Ok(new
    {
        status = ranked.Any(x => x.Eligible) ? "MatchesFound" : "NoSuitableSupplier",
        message = ranked.Any(x => x.Eligible) ? "تأمین‌کنندگان واجد شرایط از دادهٔ موجود رتبه‌بندی شدند." : "با داده‌های فعلی تأمین‌کنندهٔ واجد شرایطی تأیید نشد؛ موانع زیر را رفع یا مشخصات را بازبینی کنید.",
        requirement = new { r.Id, r.Title, r.Category, r.Quantity, r.Unit, r.RequiredWithinDays, r.RequiredDeliveryDate, r.DeliveryLocation, r.PaymentTerms },
        algorithmVersion = matchingOptions.Version, minimumScore = matchingOptions.MinimumScore,
        eligibleCount = ranked.Count(x => x.Eligible), scoreDisclaimer = "امتیاز تصمیم‌یار توضیح‌پذیر است؛ تأیید معامله، کیفیت آینده یا اعتبار مستقل را تضمین نمی‌کند.",
        results = ranked
    });
});
api.MapGet("/rfqs", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    var rfqs = await db.Rfqs.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).ToListAsync();
    var ids = rfqs.Select(x => x.Id).ToArray();
    var invitations = await db.RfqInvitations.Where(x => x.OrganizationId == organizationId && ids.Contains(x.RfqId)).ToListAsync();
    var suppliers = await db.Suppliers.ToDictionaryAsync(x => x.Id, x => x.Name);
    return (IResult)Results.Ok(rfqs.Select(x => new { x.Id, x.OrganizationId, x.RequirementId, x.Code, x.Title, x.RequirementTitle,
        x.InvitedSuppliers, x.Deadline, x.Status, x.CreatedBy, x.CreatedAt,
        invitedSupplierIds = invitations.Where(i => i.RfqId == x.Id).Select(i => i.SupplierId),
        invitations = invitations.Where(i => i.RfqId == x.Id).Select(i => new { i.SupplierId, supplierName = suppliers.GetValueOrDefault(i.SupplierId), i.Status, i.InvitedAt, i.RespondedAt }) }));
});
api.MapPost("/rfqs", async (Rfq x, ClaimsPrincipal p, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(p, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(p, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0; x.Title = x.Title?.Trim() ?? ""; x.RequirementTitle = x.RequirementTitle?.Trim() ?? ""; x.InvitedSuppliers = x.InvitedSuppliers?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(x.Title)) return (IResult)Results.BadRequest(new { message = "عنوان RFQ الزامی است." });
    if (x.Deadline <= DateTime.UtcNow) return (IResult)Results.BadRequest(new { message = "مهلت پاسخ RFQ باید در آینده باشد." });
    PurchaseRequirement? requirement;
    if (x.RequirementId.HasValue)
        requirement = await db.Requirements.FirstOrDefaultAsync(r => r.Id == x.RequirementId && r.OrganizationId == organizationId);
    else
    {
        var matches = await db.Requirements.Where(r => r.OrganizationId == organizationId && r.Title == x.RequirementTitle).Take(2).ToListAsync();
        requirement = matches.Count == 1 ? matches[0] : null;
    }
    if (requirement is null) return (IResult)Results.BadRequest(new { message = "یک درخواست خرید معتبر از همین سازمان انتخاب کنید." });
    var supplierIds = x.InvitedSupplierIds?.Where(id => id > 0).Distinct().ToArray() ?? Array.Empty<int>();
    if (supplierIds.Length == 0)
    {
        var names = x.InvitedSuppliers.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToArray();
        var matches = await db.Suppliers.Where(s => names.Contains(s.Name)).Select(s => new { s.Id, s.Name }).ToListAsync();
        if (names.Length == 0 || matches.Count != names.Length) return (IResult)Results.BadRequest(new { message = "حداقل یک تأمین‌کنندهٔ یکتا را انتخاب کنید." });
        supplierIds = matches.Select(s => s.Id).Distinct().ToArray();
    }
    var invitedSuppliers = await db.Suppliers.Where(s => supplierIds.Contains(s.Id)).OrderBy(s => s.Name).ToListAsync();
    if (invitedSuppliers.Count != supplierIds.Length) return (IResult)Results.BadRequest(new { message = "یک یا چند تأمین‌کنندهٔ دعوت‌شده پیدا نشد." });
    x.RequirementId = requirement.Id; x.RequirementTitle = requirement.Title;
    x.InvitedSupplierIds = supplierIds; x.InvitedSuppliers = string.Join("، ", invitedSuppliers.Select(s => s.Name));
    x.OrganizationId = organizationId.Value; x.CreatedAt = DateTime.UtcNow; x.CreatedBy = p.Identity?.Name ?? "کاربر"; x.Status = "در انتظار پیشنهاد"; if (string.IsNullOrWhiteSpace(x.Code)) x.Code = $"RFQ-{DateTime.UtcNow:yyMMddHHmmss}-{Guid.NewGuid():N}"[..24].ToUpperInvariant();
    if (await db.Rfqs.AnyAsync(r => r.Code == x.Code)) return (IResult)Results.Conflict(new { message = "کد RFQ تکراری است." });
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        db.Rfqs.Add(x); await db.SaveChangesAsync();
        db.RfqInvitations.AddRange(supplierIds.Select(supplierId => new RfqInvitation
        {
            OrganizationId = organizationId.Value, RfqId = x.Id, SupplierId = supplierId, Status = "Invited", InvitedAt = DateTime.UtcNow
        }));
        await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("Rfq", x.Id.ToString(), "Created", x.CreatedBy, JsonSerializer.Serialize(new { x.Code, x.Title, x.RequirementTitle }), organizationCode));
        await db.SaveChangesAsync();
    });
    return Results.Created($"/api/rfqs/{x.Id}", x);
});
api.MapGet("/offers", async (ClaimsPrincipal principal, AppDb db) =>
{
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    var offers = await db.Offers.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).ToListAsync();
    // Keep the product filter inside SQL as a correlated EXISTS query. Passing a local
    // int[] to Contains() here can make EF Core evaluate a ReadOnlySpan<int> parameter
    // expression at runtime (the failure reported on /api/offers).
    var histories = offers.Any(o => o.ProductId > 0)
        ? await db.PurchaseHistory
            .Where(x => x.OrganizationId == organizationId && x.Currency == "IRR" && x.ProductId > 0 && db.Offers.Any(o => o.OrganizationId == organizationId && o.ProductId == x.ProductId))
            .OrderByDescending(x => x.PurchasedAt)
            .ThenByDescending(x => x.Id)
            .ToListAsync()
        : new List<PurchaseHistory>();
    var suppliers = await db.Suppliers.ToDictionaryAsync(x => x.Id, x => x.Name);
    var latest = histories.GroupBy(x => (x.ProductId, x.Unit, x.Currency)).ToDictionary(g => g.Key, g => g.First());
    return Results.Ok(offers.Select(o => {
        latest.TryGetValue((o.ProductId, o.Unit, "IRR"), out var h);
        var priceChangePercent = h is null || h.UnitPrice <= 0 ? (decimal?)null : Math.Round((o.UnitPrice - h.UnitPrice) / h.UnitPrice * 100m, 2);
        return new { o.Id, o.RfqId, o.SupplierId, o.RfqCode, o.SupplierName, o.ProductId, o.ProductDescription, o.Unit, o.UnitPrice, o.Quantity, o.DeliveryDays, o.PaymentTerms, o.TechnicalFit, o.ValidUntil, o.Notes, o.CreatedAt,
            latestPurchasePrice = h?.UnitPrice, latestPurchaseDate = h?.PurchasedAt,
            latestPurchaseSupplier = h is not null && suppliers.TryGetValue(h.SupplierId, out var sn) ? sn : null, latestPurchaseUnit = h?.Unit, latestPurchaseCurrency = h?.Currency, priceChangePercent };
    }));
});
api.MapGet("/products/{productId:int}/last-purchase", async (int productId, ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    if (!await db.Products.AnyAsync(x => x.Id == productId)) return (IResult)Results.NotFound(new { message = "کالا پیدا نشد." });
    var product = await db.Products.FirstAsync(x => x.Id == productId);
    var h = await db.PurchaseHistory.Where(x => x.OrganizationId == organizationId && x.ProductId == productId && x.Unit == product.Unit && x.Currency == "IRR").OrderByDescending(x => x.PurchasedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync();
    if (h is null) return (IResult)Results.Ok(new { hasHistory = false });
    var supplier = await db.Suppliers.Where(x => x.Id == h.SupplierId).Select(x => x.Name).FirstOrDefaultAsync();
    return (IResult)Results.Ok(new { hasHistory = true, price = h.UnitPrice, date = h.PurchasedAt, supplierName = supplier, unit = h.Unit, currency = h.Currency, quantity = h.Quantity });
});
api.MapGet("/purchase-history", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    return (IResult)Results.Ok(await db.PurchaseHistory.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.PurchasedAt).ToListAsync());
});
api.MapPost("/purchase-history", async (PurchaseHistory x, ClaimsPrincipal p, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(p, db, "OrgAdmin", "FinanceManager")) return (IResult)Results.Forbid();
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(p, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0;
    x.ConfirmationReference = x.ConfirmationReference?.Trim() ?? "";
    if (x.ProductId <= 0 || x.SupplierId <= 0 || x.UnitPrice <= 0 || x.Quantity <= 0 || x.PurchasedAt == default || x.PurchasedAt.Date > DateTime.UtcNow.Date)
        return (IResult)Results.BadRequest(new { message = "کالا، تأمین‌کننده، قیمت، مقدار و تاریخ خرید معتبر الزامی است." });
    var product = await db.Products.FirstOrDefaultAsync(z => z.Id == x.ProductId);
    if (product is null) return (IResult)Results.BadRequest(new { message = "کالای انتخاب‌شده معتبر نیست." });
    if (!await db.Suppliers.AnyAsync(z => z.Id == x.SupplierId)) return (IResult)Results.BadRequest(new { message = "تأمین‌کننده انتخاب‌شده معتبر نیست." });
    if (x.ConfirmationReference.Length > 180) return (IResult)Results.BadRequest(new { message = "شماره سند حداکثر ۱۸۰ نویسه می‌تواند باشد." });
    x.Unit = product.Unit;
    x.Currency = "IRR";
    x.OrganizationId = organizationId.Value;
    x.ConfirmedBy = p.Identity?.Name ?? "کاربر";
    x.ConfirmedAt = DateTime.UtcNow;
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        db.PurchaseHistory.Add(x); await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("PurchaseHistory", x.Id.ToString(), "Confirmed", x.ConfirmedBy, JsonSerializer.Serialize(new { x.ProductId, x.SupplierId, x.UnitPrice, x.Quantity, x.PurchasedAt, x.ConfirmationReference }), organizationCode));
        await db.SaveChangesAsync();
    });
    return (IResult)Results.Created($"/api/purchase-history/{x.Id}", new { x.Id, message = "سابقه خرید قطعی ثبت شد." });
});
api.MapPost("/offers", async (Offer x, ClaimsPrincipal principal, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0; x.RfqCode = x.RfqCode?.Trim() ?? ""; x.SupplierName = x.SupplierName?.Trim() ?? "";
    x.ProductDescription = x.ProductDescription?.Trim() ?? ""; x.Unit = x.Unit?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(x.RfqCode) || string.IsNullOrWhiteSpace(x.SupplierName) || x.ProductId <= 0 || string.IsNullOrWhiteSpace(x.ProductDescription) || string.IsNullOrWhiteSpace(x.Unit)) return (IResult)Results.BadRequest(new { message = "کد RFQ، تأمین‌کننده، کالا، شرح کالا و واحد الزامی است." });
    var rfq = await db.Rfqs.FirstOrDefaultAsync(r => (x.RfqId.HasValue ? r.Id == x.RfqId : r.Code == x.RfqCode) && r.OrganizationId == organizationId);
    if (rfq is null) return (IResult)Results.BadRequest(new { message = "RFQ در سازمان شما پیدا نشد." });
    x.RfqId = rfq.Id; x.RfqCode = rfq.Code;
    Supplier? supplier;
    if (x.SupplierId.HasValue) supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == x.SupplierId.Value);
    else
    {
        var matches = await db.Suppliers.Where(s => s.Name == x.SupplierName).Take(2).ToListAsync();
        supplier = matches.Count == 1 ? matches[0] : null;
    }
    if (supplier is null) return (IResult)Results.BadRequest(new { message = "تأمین‌کنندهٔ شناسه‌دار پیدا نشد." });
    x.SupplierId = supplier.Id; x.SupplierName = supplier.Name;
    var hasInvitations = await db.RfqInvitations.AnyAsync(i => i.RfqId == rfq.Id && i.OrganizationId == organizationId);
    var invitation = await db.RfqInvitations.FirstOrDefaultAsync(i => i.RfqId == rfq.Id && i.SupplierId == supplier.Id && i.OrganizationId == organizationId);
    if (hasInvitations && invitation is null) return (IResult)Results.BadRequest(new { message = "این تأمین‌کننده برای RFQ انتخاب‌شده دعوت نشده است." });
    var selectedProduct = await db.Products.FirstOrDefaultAsync(p => p.Id == x.ProductId);
    if (selectedProduct is null) return (IResult)Results.BadRequest(new { message = "کالای انتخاب‌شده معتبر نیست." });
    if (!string.Equals(x.Unit, selectedProduct.Unit, StringComparison.Ordinal)) return (IResult)Results.BadRequest(new { message = "واحد پیشنهاد باید با واحد پایه کالای کاتالوگ یکسان باشد تا مقایسه قیمت معتبر بماند." });
    if (x.UnitPrice <= 0 || x.Quantity <= 0 || x.DeliveryDays <= 0) return (IResult)Results.BadRequest(new { message = "قیمت، مقدار و زمان تحویل باید بیشتر از صفر باشند." });
    if (x.ValidUntil <= DateTime.UtcNow) return (IResult)Results.BadRequest(new { message = "تاریخ اعتبار پیشنهاد باید در آینده باشد." });
    x.OrganizationId = organizationId.Value; x.CreatedAt = DateTime.UtcNow;
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        if (invitation is not null) { invitation.Status = "Responded"; invitation.RespondedAt = DateTime.UtcNow; }
        db.Offers.Add(x); await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("Offer", x.Id.ToString(), "Submitted", principal.Identity?.Name ?? "کاربر", JsonSerializer.Serialize(new { x.RfqCode, x.SupplierName, x.ProductId, x.UnitPrice, x.Quantity }), organizationCode));
        await db.SaveChangesAsync();
    });
    return Results.Created($"/api/offers/{x.Id}", x);
});
api.MapGet("/evidence", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    return (IResult)Results.Ok(await db.Evidence.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).ToListAsync());
});
api.MapPost("/evidence", async (Evidence x, ClaimsPrincipal principal, AppDb db) => {
    if (!await OrganizationAccess.HasAnyRoleAsync(principal, db, "OrgAdmin", "ProcurementManager", "ProcurementExpert")) return (IResult)Results.Forbid();
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0; x.SupplierName = x.SupplierName?.Trim() ?? ""; x.Claim = x.Claim?.Trim() ?? ""; x.Notes = x.Notes?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(x.SupplierName) || string.IsNullOrWhiteSpace(x.Claim)) return (IResult)Results.BadRequest(new { message = "نام تأمین‌کننده و شرح ادعا الزامی است." });
    if (!await db.Suppliers.AnyAsync(s => s.Name == x.SupplierName)) return (IResult)Results.BadRequest(new { message = "تأمین‌کننده در سامانه پیدا نشد." });
    var sources = new[] { "اظهار شرکت", "کاتالوگ", "سند بارگذاری‌شده", "منبع رسمی", "بازرسی مستقل", "شواهد معامله" };
    var statuses = await db.LookupOptions.Where(o => o.Group == "evidence-status" && o.IsActive).Select(o => o.Value).ToListAsync();
    if (!sources.Contains(x.Source) || !statuses.Contains(x.Status)) return (IResult)Results.BadRequest(new { message = "منبع یا وضعیت شواهد معتبر نیست." });
    x.OrganizationId = organizationId.Value; x.CreatedAt = DateTime.UtcNow;
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        db.Evidence.Add(x); await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("Evidence", x.Id.ToString(), "ClaimRecorded", principal.Identity?.Name ?? "کاربر", JsonSerializer.Serialize(new { x.SupplierName, x.Claim, x.Source, x.Status }), organizationCode));
        await db.SaveChangesAsync();
    });
    return (IResult)Results.Created($"/api/evidence/{x.Id}", x);
});
api.MapGet("/feedback", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    return (IResult)Results.Ok(await db.Feedback.Where(x => x.OrganizationId == organizationId).OrderByDescending(x => x.CreatedAt).ToListAsync());
});
api.MapPost("/feedback", async (Feedback x, ClaimsPrincipal p, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(p, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    x.Id = 0; x.Description = x.Description?.Trim() ?? "";
    var types = new[] { "مشکل", "پیشنهاد", "نقص اطلاعات", "خطا", "رضایت" };
    var modules = new[] { "عمومی", "شرکت‌ها", "تأمین‌کنندگان", "کاتالوگ", "درخواست خرید", "کشف تأمین‌کننده", "RFQ", "پیشنهادها", "شواهد", "گزارش‌ها" };
    if (!types.Contains(x.Type) || !modules.Contains(x.Module)) return (IResult)Results.BadRequest(new { message = "نوع بازخورد یا بخش نرم‌افزار معتبر نیست." });
    if (x.Rating < 1 || x.Rating > 5) return (IResult)Results.BadRequest(new { message = "امتیاز باید بین ۱ تا ۵ باشد." });
    if (string.IsNullOrWhiteSpace(x.Description) || x.Description.Length < 10) return (IResult)Results.BadRequest(new { message = "شرح بازخورد باید حداقل ۱۰ نویسه باشد." });
    x.OrganizationId = organizationId.Value; x.CreatedAt = DateTime.UtcNow; x.UserName = p.Identity?.Name ?? "کاربر";
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    await OrganizationAccess.ExecuteInTransactionAsync(db, async () =>
    {
        db.Feedback.Add(x); await db.SaveChangesAsync();
        db.AuditEvents.Add(OrganizationAccess.CreateAuditEvent("Feedback", x.Id.ToString(), "Submitted", x.UserName, JsonSerializer.Serialize(new { x.Type, x.Module, x.Rating }), organizationCode));
        await db.SaveChangesAsync();
    });
    return (IResult)Results.Created($"/api/feedback/{x.Id}", x);
});
api.MapGet("/audit-events", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    var organizationCode = await OrganizationAccess.GetOrganizationCodeAsync(organizationId.Value, db);
    return (IResult)Results.Ok(await db.AuditEvents.AsNoTracking().Where(x => x.OrganizationCode == organizationCode)
        .OrderByDescending(x => x.OccurredAt).Take(100).ToListAsync());
});
api.MapGet("/reports", async (ClaimsPrincipal principal, AppDb db) => {
    var organizationId = await OrganizationAccess.GetDefaultOrganizationIdAsync(principal, db);
    if (organizationId is null) return (IResult)Results.Forbid();
    var organizationRfqs = db.Rfqs.Where(x => x.OrganizationId == organizationId);
    var closedRfqCount = await organizationRfqs.CountAsync(x => x.Deadline <= DateTime.UtcNow);
    var respondedClosedRfqCount = await organizationRfqs.CountAsync(x => x.Deadline <= DateTime.UtcNow && db.Offers.Any(o => o.OrganizationId == organizationId && o.RfqId == x.Id));
    var purchaseHistory = db.PurchaseHistory.Where(x => x.OrganizationId == organizationId);
    var claims = db.EvidenceClaims.Where(x => x.OrganizationId == organizationId);
    var claimCount = await claims.CountAsync();
    var claimsWithDocuments = await claims.CountAsync(c => db.EvidenceDocuments.Any(d => d.ClaimId == c.Id));
    return (IResult)Results.Ok(new {
        users = await db.UserOrganizationMemberships.CountAsync(x => x.OrganizationId == organizationId && x.IsActive),
        companies = await db.Companies.CountAsync(), suppliers = await db.Suppliers.CountAsync(), products = await db.Products.CountAsync(),
        requirements = await db.Requirements.CountAsync(x => x.OrganizationId == organizationId),
        rfqs = await organizationRfqs.CountAsync(), offers = await db.Offers.CountAsync(x => x.OrganizationId == organizationId),
        feedback = await db.Feedback.CountAsync(x => x.OrganizationId == organizationId),
        purchaseOrders = await db.PurchaseOrders.CountAsync(x => x.OrganizationId == organizationId),
        ordersAwaitingReplacement = await db.PurchaseOrders.CountAsync(x => x.OrganizationId == organizationId && x.Status == "RequiresReplacement"),
        acceptedDeliveryQuantity = await db.DeliveryReceipts.Where(x => x.OrganizationId == organizationId).Select(x => (decimal?)x.AcceptedQuantity).SumAsync() ?? 0m,
        invoices = await db.PurchaseInvoices.CountAsync(x => x.OrganizationId == organizationId),
        matchedInvoices = await db.PurchaseInvoices.CountAsync(x => x.OrganizationId == organizationId && x.MatchStatus == "Matched"),
        mismatchedInvoices = await db.PurchaseInvoices.CountAsync(x => x.OrganizationId == organizationId && x.MatchStatus == "Mismatch"),
        currentInventorySnapshots = await db.InventorySnapshots.CountAsync(x => x.OrganizationId == organizationId && x.ReportedAt >= DateTime.UtcNow.AddDays(-7)),
        staleInventorySnapshots = await db.InventorySnapshots.CountAsync(x => x.OrganizationId == organizationId && x.ReportedAt < DateTime.UtcNow.AddDays(-7)),
        supplierCapabilityReports = await db.SupplierProductCapabilities.CountAsync(x => x.OrganizationId == organizationId),
        verifiedSupplierCapabilities = await db.SupplierProductCapabilities.CountAsync(x => x.OrganizationId == organizationId && x.Status == "VerifiedByBuyer"),
        supplierRelationships = await db.SupplierRelationships.CountAsync(x => x.OrganizationId == organizationId),
        buyerVerifiedRelationships = await db.SupplierRelationships.CountAsync(x => x.OrganizationId == organizationId && x.Status == "VerifiedByBuyer"),
        completedPurchases = await purchaseHistory.CountAsync(),
        confirmedPurchaseValue = await purchaseHistory.Select(x => (decimal?)(x.UnitPrice * x.Quantity)).SumAsync() ?? 0m,
        closedRfqs = closedRfqCount, respondedClosedRfqs = respondedClosedRfqCount,
        rfqResponseRate = closedRfqCount == 0 ? (decimal?)null : Math.Round(respondedClosedRfqCount * 100m / closedRfqCount, 1),
        evidenceClaims = claimCount, claimsWithDocuments,
        evidenceDocumentCoverage = claimCount == 0 ? (decimal?)null : Math.Round(claimsWithDocuments * 100m / claimCount, 1),
        claimsVerifiedByBuyer = await claims.CountAsync(x => x.Status == "VerifiedByBuyer"),
        evidenceByStatus = await claims.GroupBy(x => x.Status).Select(g => new { status = g.Key, count = g.Count() }).ToListAsync(),
        feedbackByType = await db.Feedback.Where(x => x.OrganizationId == organizationId).GroupBy(x => x.Type).Select(g => new { type = g.Key, count = g.Count() }).ToListAsync()
    });
});

app.MapEvidenceEndpoints();
app.MapProcurementLifecycleEndpoints();
app.MapSupplyNetworkEndpoints();
app.MapOrganizationAdminEndpoints();

app.MapFallbackToFile("index.html");
app.Run();

record LoginRequest(string Username, string Password, bool RememberMe = false);
record ChangePasswordRequest(string CurrentPassword, string NewPassword);
static class PasswordUtil {
    public static string Hash(string password) { var salt = RandomNumberGenerator.GetBytes(16); var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120000, HashAlgorithmName.SHA256, 32); return Convert.ToBase64String(salt) + "." + Convert.ToBase64String(hash); }
    public static bool Verify(string password, string encoded) { try { var p = encoded.Split('.'); var salt = Convert.FromBase64String(p[0]); var expected = Convert.FromBase64String(p[1]); var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, 120000, HashAlgorithmName.SHA256, expected.Length); return CryptographicOperations.FixedTimeEquals(expected, actual); } catch { return false; } }
}
