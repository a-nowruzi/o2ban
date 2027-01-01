using System.Globalization;
using System.Text.RegularExpressions;
using O2Ban.ValidationWorkspace.Models;

namespace O2Ban.ValidationWorkspace.Services;

public sealed class MatchingOptions
{
    public string Version { get; set; } = "0.8.0";
    public int MinimumScore { get; set; } = 60;
    public int MinimumTechnicalScore { get; set; } = 60;
    public int MinimumPaymentCompatibilityScore { get; set; } = 70;
    public int MaximumCapacityAgeDays { get; set; } = 30;
    public int MaximumPriceAgeDays { get; set; } = 365;
    public int MinimumPriceSampleCount { get; set; } = 3;
    public int MinimumReliabilitySampleCount { get; set; } = 3;
    public Dictionary<string, int> Weights { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Technical"] = 35, ["Payment"] = 15, ["Capacity"] = 15, ["Delivery"] = 12,
        ["Geography"] = 5, ["Reliability"] = 10, ["Evidence"] = 5, ["Price"] = 3
    };

    public int Weight(string key) => Math.Clamp(Weights.GetValueOrDefault(key), 0, 100);
}

public sealed record PaymentTermsProfile(
    string Original, bool IsParsed, string Instrument, int? InstallmentCount, int? IntervalDays,
    int? NetDays, decimal? AdvancePercent, string Summary, string? ParseNote);

public sealed record MatchCriterion(int? Score, int Weight, string Status, string Evidence);

public sealed record SupplierMatchResult(
    int SupplierId, string Name, string City, int? ProductId, string? ProductName, int Score,
    int DataCoveragePercent, bool Eligible, string[] Reasons, string[] Blockers, string[] Warnings,
    Dictionary<string, MatchCriterion> Breakdown, PaymentTermsProfile RequestedPayment,
    PaymentTermsProfile SupplierPayment, string AlgorithmVersion);

public static class PaymentTermsAnalyzer
{
    private static readonly Dictionary<string, int> NumberWords = new(StringComparer.Ordinal)
    {
        ["یک"] = 1, ["اول"] = 1, ["دو"] = 2, ["دوم"] = 2, ["سه"] = 3, ["سوم"] = 3,
        ["چهار"] = 4, ["چهارم"] = 4, ["پنج"] = 5, ["پنجم"] = 5, ["شش"] = 6,
        ["ششم"] = 6, ["هفت"] = 7, ["هفتم"] = 7, ["هشت"] = 8, ["هشتم"] = 8,
        ["نه"] = 9, ["نهم"] = 9, ["ده"] = 10, ["دهم"] = 10, ["یازده"] = 11,
        ["دوازده"] = 12
    };

    private static readonly Regex NumberAndUnit = new(
        @"(?<number>\d+|یک|اول|دو|دوم|سه|سوم|چهار|چهارم|پنج|پنجم|شش|ششم|هفت|هفتم|هشت|هشتم|نه|نهم|ده|دهم|یازده|دوازده)\s*(?<unit>روز(?:ه|ه‌ای|انه)?|هفته(?:ای|‌ای|گی)?|ماه(?:ه|ه‌ای|انه)?|سال(?:ه|انه)?)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static PaymentTermsProfile Parse(string? source)
    {
        var original = source?.Trim() ?? "";
        var text = Normalize(original);
        if (text.Length == 0)
            return new PaymentTermsProfile(original, false, "Unknown", null, null, null, null, "ثبت نشده", "شرایط پرداخت وارد نشده است.");

        var instrument = text.Contains("چک", StringComparison.Ordinal) ? "Check"
            : text.Contains("نقد", StringComparison.Ordinal) || text.Contains("نقدی", StringComparison.Ordinal) ? "Cash"
            : text.Contains("حواله", StringComparison.Ordinal) || text.Contains("انتقال بانکی", StringComparison.Ordinal) ? "BankTransfer"
            : text.Contains("اعتب", StringComparison.Ordinal) || text.Contains("روز", StringComparison.Ordinal) || text.Contains("ماه", StringComparison.Ordinal) ? "Credit"
            : "Unknown";

        int? count = null;
        if (instrument == "Check")
        {
            var countMatch = Regex.Match(text,
                @"(?<number>\d+|یک|اول|دو|دوم|سه|سوم|چهار|چهارم|پنج|پنجم|شش|ششم|هفت|هفتم|هشت|هشتم|نه|نهم|ده|دهم|یازده|دوازده)\s*(?:فقره\s*)?چک|چک\s*(?<number2>\d+|یک|اول|دو|دوم|سه|سوم|چهار|چهارم|پنج|پنجم|شش|ششم|هفت|هفتم|هشت|هشتم|نه|نهم|ده|دهم|یازده|دوازده)",
                RegexOptions.CultureInvariant);
            if (countMatch.Success)
                count = ReadNumber(countMatch.Groups["number"].Success ? countMatch.Groups["number"].Value : countMatch.Groups["number2"].Value);
        }

        int? intervalDays = null;
        int? netDays = null;
        foreach (Match match in NumberAndUnit.Matches(text))
        {
            var number = ReadNumber(match.Groups["number"].Value);
            if (number is null) continue;
            var unit = match.Groups["unit"].Value;
            var days = unit.StartsWith("روز", StringComparison.Ordinal) ? number.Value
                : unit.StartsWith("هفته", StringComparison.Ordinal) ? number.Value * 7
                : unit.StartsWith("سال", StringComparison.Ordinal) ? number.Value * 365
                : number.Value * 30;
            if (instrument == "Check" && (text.Contains("فاصل", StringComparison.Ordinal) || text.Contains("هر", StringComparison.Ordinal) || unit.Contains("ماه", StringComparison.Ordinal) || unit.Contains("هفته", StringComparison.Ordinal)))
                intervalDays ??= days;
            else
                netDays ??= days;
        }

        decimal? advance = null;
        var advanceMatch = Regex.Match(text, @"(?<value>\d+(?:\.\d+)?)\s*٪|(?<value2>\d+(?:\.\d+)?)\s*درصد", RegexOptions.CultureInvariant);
        if (advanceMatch.Success && decimal.TryParse(advanceMatch.Groups["value"].Success ? advanceMatch.Groups["value"].Value : advanceMatch.Groups["value2"].Value,
                NumberStyles.Number, CultureInfo.InvariantCulture, out var advanceValue) && advanceValue is >= 0 and <= 100)
            advance = advanceValue;

        var parsed = instrument != "Unknown" && (instrument != "Check" || count.HasValue);
        var parts = new List<string> { InstrumentLabel(instrument) };
        if (count.HasValue) parts.Add($"{count.Value} قسط/چک");
        if (intervalDays.HasValue) parts.Add($"فاصله {intervalDays.Value} روز");
        if (netDays.HasValue) parts.Add($"تسویه {netDays.Value} روزه");
        if (advance.HasValue) parts.Add($"پیش‌پرداخت {advance.Value:0.##}٪");
        var note = parsed ? null : "عبارت برای مقایسهٔ خودکار کامل یا شناخته‌شده نیست؛ بازبینی انسانی لازم است.";
        return new PaymentTermsProfile(original, parsed, instrument, count, intervalDays, netDays, advance,
            string.Join(" · ", parts), note);
    }

    public static (int Score, string Evidence) Compare(PaymentTermsProfile requested, PaymentTermsProfile supplied)
    {
        var scores = new List<(int Score, int Weight)>();
        var instrumentScore = requested.Instrument == supplied.Instrument ? 100 : 0;
        scores.Add((instrumentScore, 40));
        if (requested.InstallmentCount.HasValue)
            scores.Add((Similarity(requested.InstallmentCount.Value, supplied.InstallmentCount, 1, 100), 25));
        if (requested.IntervalDays.HasValue)
            scores.Add((Similarity(requested.IntervalDays.Value, supplied.IntervalDays, 30, 100), 25));
        if (requested.NetDays.HasValue)
            scores.Add((Similarity(requested.NetDays.Value, supplied.NetDays, 30, 100), 20));
        if (requested.AdvancePercent.HasValue && supplied.AdvancePercent.HasValue)
            scores.Add((Math.Clamp(100 - (int)Math.Round(Math.Abs(requested.AdvancePercent.Value - supplied.AdvancePercent.Value) * 2), 0, 100), 10));
        var totalWeight = scores.Sum(x => x.Weight);
        var score = totalWeight == 0 ? 0 : (int)Math.Round(scores.Sum(x => x.Score * x.Weight) / (double)totalWeight);
        var evidence = $"درخواست: {requested.Summary}؛ ثبت تأمین‌کننده: {supplied.Summary}";
        return (score, evidence);
    }

    private static int Similarity(int expected, int? actual, int tolerance, int maxPenalty)
    {
        if (!actual.HasValue) return 0;
        if (expected == actual.Value) return 100;
        return Math.Clamp(100 - (int)Math.Ceiling(Math.Abs(expected - actual.Value) / (double)Math.Max(expected, tolerance) * maxPenalty), 0, 100);
    }

    private static int? ReadNumber(string value) => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
        ? number : NumberWords.GetValueOrDefault(value) is var word && word > 0 ? word : null;

    private static string Normalize(string value)
    {
        var chars = value.Trim().Replace('ي', 'ی').Replace('ك', 'ک').Replace('‌', ' ').ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
            else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
        }
        return Regex.Replace(new string(chars).ToLowerInvariant(), @"\s+", " ");
    }

    private static string InstrumentLabel(string instrument) => instrument switch
    {
        "Check" => "چک", "Cash" => "نقدی", "BankTransfer" => "حواله", "Credit" => "اعتباری", _ => "نامشخص"
    };
}

public static class SupplierMatchingEngine
{
    private static readonly HashSet<string> StopWords = new(StringComparer.Ordinal)
    {
        "برای", "باید", "است", "عدد", "مورد", "نیاز", "خرید", "تامین", "تأمین", "قطعه", "قطعات", "با", "از", "در", "و", "یا", "به", "تا",
        "این", "آن", "یک", "های", "شود", "شده", "مربوط", "شرح", "مشخصات", "فنی", "کالا", "محصول", "درخواست", "موردنیاز", "موردنیاز"
    };

    public static SupplierMatchResult Evaluate(PurchaseRequirement requirement, Supplier supplier,
        IReadOnlyList<SupplierProductCapability> capabilities,
        IReadOnlyDictionary<int, Product> products,
        IReadOnlyList<PurchaseOrder> supplierOrders, IReadOnlyList<DeliveryReceipt> supplierReceipts,
        IReadOnlyList<PurchaseInvoice> supplierInvoices, IReadOnlyList<PurchaseHistory> organizationPurchases,
        IReadOnlyList<EvidenceClaim> supplierClaims, IReadOnlyDictionary<int, int> storedDocumentsByClaim,
        MatchingOptions options, DateTime utcNow)
    {
        var reasons = new List<string>();
        var blockers = new List<string>();
        var warnings = new List<string>();
        var breakdown = new Dictionary<string, MatchCriterion>(StringComparer.Ordinal);
        var paymentRequested = PaymentTermsAnalyzer.Parse(requirement.PaymentTerms);
        var paymentSupplied = PaymentTermsAnalyzer.Parse(supplier.PaymentTerms);

        var technical = EvaluateTechnical(requirement, capabilities, products);
        breakdown["Technical"] = new MatchCriterion(technical.Score, options.Weight("Technical"), technical.Status, technical.Evidence);
        if (!technical.Score.HasValue) blockers.Add("هیچ گزارش محصولی برای این تأمین‌کننده در سازمان وجود ندارد.");
        else if (technical.Score.Value < options.MinimumTechnicalScore) blockers.Add($"امتیاز تطبیق فنی {technical.Score.Value} از حداقل {options.MinimumTechnicalScore} کمتر است.");
        if (!technical.IsVerified) blockers.Add("توان عرضهٔ کالای مرتبط هنوز توسط خریدار بازبینی نشده است.");
        if (technical.BrandMismatch) blockers.Add("برند الزام‌شده با کالای متصل به تأمین‌کننده تطبیق ندارد.");
        if (technical.Score.HasValue && technical.Score.Value >= options.MinimumTechnicalScore && technical.IsVerified && !technical.BrandMismatch)
            reasons.Add(technical.Evidence);

        var currentCapability = technical.ProductId.HasValue
            ? capabilities.Where(x => x.ProductId == technical.ProductId.Value).OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id).FirstOrDefault()
            : null;
        var capacity = EvaluateCapacity(requirement, currentCapability, options, utcNow);
        breakdown["Capacity"] = new MatchCriterion(capacity.Score, options.Weight("Capacity"), capacity.Status, capacity.Evidence);
        if (capacity.Blocker is not null) blockers.Add(capacity.Blocker);
        else reasons.Add(capacity.Evidence);

        var delivery = EvaluateDelivery(requirement, currentCapability, options, utcNow);
        breakdown["Delivery"] = new MatchCriterion(delivery.Score, options.Weight("Delivery"), delivery.Status, delivery.Evidence);
        if (delivery.Blocker is not null) blockers.Add(delivery.Blocker);
        else if (delivery.Score.HasValue) reasons.Add(delivery.Evidence);

        if (string.IsNullOrWhiteSpace(requirement.PaymentTerms))
        {
            breakdown["Payment"] = new MatchCriterion(null, options.Weight("Payment"), "NotRequested", "شرط پرداخت برای این درخواست وارد نشده است.");
        }
        else if (!paymentRequested.IsParsed)
        {
            breakdown["Payment"] = new MatchCriterion(null, options.Weight("Payment"), "NeedsManualReview", paymentRequested.ParseNote ?? "عبارت درخواست قابل تحلیل قطعی نیست.");
            blockers.Add("شرایط پرداخت درخواست قابل‌ساختاربندی نیست؛ قبل از پیشنهاد تأمین‌کننده آن را بازنویسی یا دستی بررسی کنید.");
        }
        else if (!paymentSupplied.IsParsed)
        {
            breakdown["Payment"] = new MatchCriterion(null, options.Weight("Payment"), "Unknown", "شرایط ثبت‌شدهٔ تأمین‌کننده برای مقایسهٔ ساختاری کافی نیست.");
            blockers.Add("سازگاری شرایط پرداخت تأمین‌کننده قابل‌تأیید نیست.");
        }
        else
        {
            var payment = PaymentTermsAnalyzer.Compare(paymentRequested, paymentSupplied);
            breakdown["Payment"] = new MatchCriterion(payment.Score, options.Weight("Payment"), payment.Score >= options.MinimumPaymentCompatibilityScore ? "DeclaredCompatible" : "DeclaredIncompatible", payment.Evidence);
            if (payment.Score < options.MinimumPaymentCompatibilityScore)
                blockers.Add($"انطباق پرداخت {payment.Score} از حداقل {options.MinimumPaymentCompatibilityScore} کمتر است.");
            else
            {
                reasons.Add($"شرایط پرداخت اظهارشده پس از ساختاربندی سازگار است ({payment.Score}٪). {payment.Evidence}");
                warnings.Add("شرایط پرداخت از متن پروفایل تأمین‌کننده استخراج شده و هنوز تأیید مستقل/پیشنهاد جاری نیست.");
            }
        }

        var geography = EvaluateGeography(requirement.DeliveryLocation, supplier.City);
        breakdown["Geography"] = new MatchCriterion(geography.Score, options.Weight("Geography"), geography.Status, geography.Evidence);
        if (geography.Score.HasValue) reasons.Add(geography.Evidence); else warnings.Add(geography.Evidence);

        var reliability = EvaluateReliability(supplierOrders, supplierReceipts, supplierInvoices, options);
        breakdown["Reliability"] = new MatchCriterion(reliability.Score, options.Weight("Reliability"), reliability.Status, reliability.Evidence);
        if (reliability.Score.HasValue) reasons.Add(reliability.Evidence); else warnings.Add(reliability.Evidence);

        var evidence = EvaluateEvidence(supplier, supplierClaims, storedDocumentsByClaim, utcNow);
        breakdown["Evidence"] = new MatchCriterion(evidence.Score, options.Weight("Evidence"), evidence.Status, evidence.Evidence);
        if (evidence.Score.HasValue) reasons.Add(evidence.Evidence); else warnings.Add(evidence.Evidence);
        if (supplier.EvidenceStatus is "مشکوک" or "ردشده") blockers.Add("وضعیت شواهد تأمین‌کننده پرریسک/مردود است.");
        else if (supplier.EvidenceStatus == "دارای تناقض") warnings.Add("در اطلاعات ثبت‌شدهٔ تأمین‌کننده تناقض وجود دارد.");

        var price = EvaluatePrice(supplier.Id, technical.ProductId, technical.ProductUnit, organizationPurchases, options, utcNow);
        breakdown["Price"] = new MatchCriterion(price.Score, options.Weight("Price"), price.Status, price.Evidence);
        if (price.Score.HasValue) reasons.Add(price.Evidence); else warnings.Add(price.Evidence);

        var activeWeights = breakdown.Where(x => x.Value.Score.HasValue && x.Value.Weight > 0).ToArray();
        var totalAvailableWeight = breakdown.Values.Where(x => x.Weight > 0).Sum(x => x.Weight);
        var usedWeight = activeWeights.Sum(x => x.Value.Weight);
        var score = usedWeight == 0 ? 0 : (int)Math.Round(activeWeights.Sum(x => x.Value.Score!.Value * x.Value.Weight) / (double)usedWeight);
        var coverage = totalAvailableWeight == 0 ? 0 : (int)Math.Round(usedWeight * 100d / totalAvailableWeight);
        if (score < options.MinimumScore) blockers.Add($"امتیاز کل {score} از حداقل قابل‌نمایش {options.MinimumScore} کمتر است.");
        if (coverage < 60) warnings.Add($"پوشش دادهٔ امتیازدهی {coverage}٪ است؛ بخش قابل‌توجهی از معیارها دادهٔ قابل‌مقایسه ندارد.");
        if (reasons.Count == 0) warnings.Add("هیچ معیار تأییدشده‌ای برای پشتیبانی از این پیشنهاد پیدا نشد.");
        return new SupplierMatchResult(supplier.Id, supplier.Name, supplier.City, technical.ProductId, technical.ProductName,
            score, coverage, blockers.Count == 0, reasons.Distinct().ToArray(), blockers.Distinct().ToArray(), warnings.Distinct().ToArray(),
            breakdown, paymentRequested, paymentSupplied, options.Version);
    }

    private static TechnicalResult EvaluateTechnical(PurchaseRequirement request,
        IReadOnlyList<SupplierProductCapability> capabilities, IReadOnlyDictionary<int, Product> products)
    {
        var latestCapabilities = capabilities.GroupBy(x => x.ProductId)
            .Select(group => group.OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id).First()).ToArray();
        var candidates = latestCapabilities.Where(x => products.ContainsKey(x.ProductId)).Select(capability => (Capability: capability, Product: products[capability.ProductId]))
            .Where(x => Normalize(x.Product.Category) == Normalize(request.Category)).ToList();
        var brandRequired = !string.IsNullOrWhiteSpace(request.Brand);
        var brandMismatch = brandRequired && candidates.Count > 0 && !candidates.Any(x => Normalize(x.Product.Brand) == Normalize(request.Brand));
        if (brandRequired) candidates = candidates.Where(x => Normalize(x.Product.Brand) == Normalize(request.Brand)).ToList();
        if (candidates.Count == 0)
            return new TechnicalResult(capabilities.Count == 0 ? null : 0, "NoExactProduct", false, brandMismatch, null, null, null,
                brandMismatch ? "برند موردنیاز در گزارش کالایی سازمان پیدا نشد." : "کالای گزارش‌شده در این سازمان با گروه کالایی درخواست منطبق نیست.");

        var requestTokens = Tokens($"{request.Title} {request.Description} {request.Brand}");
        var best = candidates.Select(candidate =>
        {
            var product = candidate.Product;
            var supplierTokens = Tokens($"{product.Name} {product.TechnicalDescription} {product.Brand}");
            var overlap = requestTokens.Count == 0 ? 50 : (int)Math.Round(requestTokens.Intersect(supplierTokens).Count() * 100d / requestTokens.Count);
            var verified = candidate.Capability.Status == "VerifiedByBuyer";
            var score = Math.Clamp(20 + (verified ? 25 : 10) + (brandRequired ? 20 : 15) + (int)Math.Round(overlap * 0.4), 0, 100);
            return new { Capability = candidate.Capability, Product = product, Score = score, Verified = verified, Overlap = overlap };
        }).OrderByDescending(x => x.Verified).ThenByDescending(x => x.Score).First();
        var technicalStatus = best.Verified ? "VerifiedByBuyer" : "NeedsBuyerReview";
        var evidence = $"پیوند کاتالوگ «{best.Product.Name}» و گروه «{best.Product.Category}»؛ پوشش واژه‌های مشخصات {best.Overlap}٪، وضعیت بازبینی {technicalStatus}.";
        return new TechnicalResult(best.Score, technicalStatus, best.Verified, false, best.Capability.ProductId, best.Product.Name, best.Product.Unit, evidence);
    }

    private static Assessment EvaluateCapacity(PurchaseRequirement request, SupplierProductCapability? capability, MatchingOptions options, DateTime now)
    {
        if (capability is null)
            return new Assessment(null, "Unknown", "ظرفیت قابل‌عرضه برای کالای مرتبط ثبت نشده است.", "ظرفیت کالای مرتبط ثبت نشده؛ سامانه نمی‌تواند مقدار درخواستی را تأیید کند.");
        if (capability.Unit != request.Unit)
            return new Assessment(0, "UnitMismatch", $"واحد ظرفیت ({capability.Unit}) با واحد درخواست ({request.Unit}) یکی نیست.", "واحد ظرفیت تأمین‌کننده با واحد درخواست یکسان نیست.");
        if (capability.ReportedAt < now.AddDays(-options.MaximumCapacityAgeDays))
            return new Assessment(null, "Stale", $"گزارش ظرفیت قدیمی‌تر از {options.MaximumCapacityAgeDays} روز است.", "گزارش ظرفیت تازه نیست؛ مقدار فعلی را دوباره تأیید کنید.");
        if (capability.Status != "VerifiedByBuyer")
            return new Assessment(null, "Unverified", "ظرفیت فقط اظهار شده و توسط خریدار بازبینی نشده است.", "ظرفیت اظهارشده هنوز تأیید خریدار ندارد.");
        var capacity = capability.AvailableQuantity;
        if (capacity < request.Quantity)
            return new Assessment(0, "Insufficient", $"ظرفیت تأییدشده {capacity:0.##} از مقدار درخواست {request.Quantity:0.##} کمتر است.", "ظرفیت تأییدشده برای مقدار کامل درخواست کافی نیست.");
        var ratio = capacity / request.Quantity;
        var score = Math.Clamp(70 + (int)Math.Round(Math.Min(1, (double)(ratio - 1) / 0.5) * 30), 70, 100);
        return new Assessment(score, "Verified", $"ظرفیت تأییدشده {capacity:0.##} {capability.Unit} برای درخواست {request.Quantity:0.##} {request.Unit}.", "ظرفیت تأییدشده برای پوشش مقدار درخواستی کافی است.");
    }

    private static Assessment EvaluateDelivery(PurchaseRequirement request, SupplierProductCapability? capability, MatchingOptions options, DateTime now)
    {
        var allowedDays = request.RequiredWithinDays;
        if (request.RequiredDeliveryDate.HasValue)
        {
            var dateDays = Math.Max(0, (int)Math.Floor((request.RequiredDeliveryDate.Value.Date - now.Date).TotalDays));
            allowedDays = allowedDays > 0 ? Math.Min(allowedDays, dateDays) : dateDays;
        }
        if (allowedDays <= 0) return new Assessment(null, "NotSpecified", "مهلت تحویل قابل‌محاسبه نیست.", "مهلت تحویل درخواست قابل‌محاسبه نیست.");
        if (capability is null || capability.LeadTimeDays <= 0)
            return new Assessment(null, "Unknown", "زمان تحویل همین کالا ثبت نشده است.", "زمان تحویل کالای مرتبط ثبت نشده است.");
        if (capability.ReportedAt < now.AddDays(-options.MaximumCapacityAgeDays))
            return new Assessment(null, "Stale", $"گزارش زمان تحویل قدیمی‌تر از {options.MaximumCapacityAgeDays} روز است.", "زمان تحویل از گزارش تازه و قابل استفاده پشتیبانی نمی‌شود.");
        if (capability.Status != "VerifiedByBuyer")
            return new Assessment(null, "Unverified", "زمان تحویل در پیوند کالایی تأیید نشده است.", "زمان تحویل اظهار شده اما هنوز بازبینی نشده است.");
        if (capability.LeadTimeDays > allowedDays)
            return new Assessment(0, "TooSlow", $"زمان اعلام‌شده {capability.LeadTimeDays} روز از مهلت {allowedDays} روزه بیشتر است.", "زمان تحویل تأییدشده از مهلت درخواست بیشتر است.");
        var score = Math.Clamp(100 - (int)Math.Round(capability.LeadTimeDays * 40d / allowedDays), 60, 100);
        return new Assessment(score, "Verified", $"زمان تحویل تأییدشده {capability.LeadTimeDays} روز در مهلت {allowedDays} روزه است.", "زمان تحویل تأییدشده در مهلت درخواست قرار می‌گیرد.");
    }

    private static Assessment EvaluateGeography(string? destination, string? supplierCity)
    {
        if (string.IsNullOrWhiteSpace(destination) || string.IsNullOrWhiteSpace(supplierCity))
            return new Assessment(null, "Unknown", "شهر مبدأ یا مقصد برای محاسبهٔ موقعیت موجود نیست؛ فاصلهٔ جغرافیایی حدس زده نمی‌شود.", "شهر مبدأ یا مقصد برای محاسبهٔ جغرافیایی ثبت نشده است.");
        var dest = Normalize(destination);
        var city = Normalize(supplierCity);
        if (dest.Contains(city, StringComparison.Ordinal) || city.Contains(dest, StringComparison.Ordinal))
            return new Assessment(100, "SameCity", $"شهر ثبت‌شدهٔ تأمین‌کننده ({supplierCity}) در محل تحویل دیده شد؛ کیلومتر/هزینهٔ حمل محاسبه نشده است.", $"شهر تأمین‌کننده با متن محل تحویل هم‌خوان است ({supplierCity}).");
        return new Assessment(null, "UnknownTransport", $"شهر تأمین‌کننده ({supplierCity}) با متن محل تحویل یکسان نیست؛ فاصله، زمان حمل و پوشش مسیر دادهٔ تأییدشده ندارد.", "مبدأ و مقصد متفاوت‌اند و برای فاصله/هزینهٔ واقعی حمل دادهٔ مکانی وجود ندارد.");
    }

    private static Assessment EvaluateReliability(IReadOnlyList<PurchaseOrder> orders, IReadOnlyList<DeliveryReceipt> receipts,
        IReadOnlyList<PurchaseInvoice> invoices, MatchingOptions options)
    {
        var metrics = new List<(double Score, int Weight)>();
        var completedReceipts = receipts.Where(x => x.InspectionStatus != "PendingInspection").ToList();
        var inspectedOrders = orders.Count(order => completedReceipts.Any(receipt => receipt.PurchaseOrderId == order.Id));
        var inspectedQuantity = completedReceipts.Sum(x => x.AcceptedQuantity + x.RejectedQuantity);
        if (inspectedQuantity > 0 && inspectedOrders >= options.MinimumReliabilitySampleCount)
        {
            var accepted = completedReceipts.Sum(x => x.AcceptedQuantity);
            metrics.Add(((double)(accepted * 100m / inspectedQuantity), 50));
        }
        var completedOnTime = orders.Select(order => new
            {
                Order = order,
                Accepted = receipts.Where(x => x.PurchaseOrderId == order.Id).Sum(x => x.AcceptedQuantity),
                LastAcceptedAt = receipts.Where(x => x.PurchaseOrderId == order.Id && x.AcceptedQuantity > 0).Select(x => (DateTime?)x.ReceivedAt).Max()
            })
            .Where(x => x.Accepted >= x.Order.Quantity && x.LastAcceptedAt.HasValue && x.Order.ExpectedDeliveryAt.HasValue).ToList();
        if (completedOnTime.Count >= options.MinimumReliabilitySampleCount)
            metrics.Add((completedOnTime.Count(x => x.LastAcceptedAt!.Value <= x.Order.ExpectedDeliveryAt!.Value) * 100d / completedOnTime.Count, 35));
        var checkedInvoices = invoices.Where(x => x.MatchStatus is "Matched" or "Mismatch").ToList();
        var checkedInvoiceOrders = checkedInvoices.Select(x => x.PurchaseOrderId).Distinct().Count();
        if (checkedInvoiceOrders >= options.MinimumReliabilitySampleCount)
            metrics.Add((checkedInvoices.Count(x => x.MatchStatus == "Matched") * 100d / checkedInvoices.Count, 15));
        if (metrics.Count == 0)
            return new Assessment(null, "InsufficientObservedTransactions", $"برای سنجش پایدار هر شاخص حداقل {options.MinimumReliabilitySampleCount} سفارش لازم است؛ سفارش بازرسی‌شده {inspectedOrders}، تحویل کامل به‌موقع {completedOnTime.Count}، سفارش دارای فاکتور بررسی‌شده {checkedInvoiceOrders}.", "سابقهٔ معاملهٔ سازمانی هنوز به حداقل نمونهٔ لازم برای امتیاز قابلیت اتکا نرسیده است.");
        var score = (int)Math.Round(metrics.Sum(x => x.Score * x.Weight) / metrics.Sum(x => x.Weight));
        return new Assessment(score, "ObservedTransactions", $"از {orders.Count} سفارش سازمانی؛ شاخص‌های کیفیت/تحویل/فاکتور فقط با حداقل {options.MinimumReliabilitySampleCount} سفارش واجد داده وارد امتیاز شدند.", $"امتیاز از نتیجهٔ ثبت‌شدهٔ معاملات همین سازمان محاسبه شد ({score}٪).");
    }

    private static Assessment EvaluateEvidence(Supplier supplier, IReadOnlyList<EvidenceClaim> claims,
        IReadOnlyDictionary<int, int> documentsByClaim, DateTime now)
    {
        var validClaims = claims.Where(x => !x.ValidUntil.HasValue || x.ValidUntil.Value >= now).ToList();
        var verified = validClaims.Where(x => x.Status == "VerifiedByBuyer").ToList();
        if (verified.Count > 0)
        {
            var storedFiles = verified.Sum(x => documentsByClaim.GetValueOrDefault(x.Id));
            var score = Math.Min(100, 55 + verified.Count * 10 + storedFiles * 10);
            return new Assessment(score, "BuyerReviewed", $"{verified.Count} ادعای دارای بازبینی خریدار و {storedFiles} فایل ثبت‌شده؛ تأیید فقط در محدودهٔ همان ادعاست.", $"ادعاهای دارای بازبینی خریدار: {verified.Count}.");
        }
        if (validClaims.Count > 0)
            return new Assessment(25, "DeclaredClaims", $"{validClaims.Count} ادعا ثبت شده اما ادعای تأییدشدهٔ فعالی وجود ندارد.", "ادعا ثبت شده ولی بازبینی خریدار کامل نشده است.");
        if (supplier.EvidenceStatus is "دارای مدرک" or "تأییدشده توسط شرکت")
            return new Assessment(15, "SupplierDeclared", "وضعیت پروفایل توسط خود تأمین‌کننده/در رکورد قدیمی ثبت شده و اعتبارسنجی مستقل نیست.", "وضعیت شواهد فقط در پروفایل اعلام شده است.");
        return new Assessment(null, "Unknown", "ادعای دارای بازبینی در این سازمان موجود نیست.", "برای اعتبارسنجی از شواهد قابل‌بررسی کافی برخوردار نیست.");
    }

    private static Assessment EvaluatePrice(int supplierId, int? productId, string? unit,
        IReadOnlyList<PurchaseHistory> purchases, MatchingOptions options, DateTime now)
    {
        if (!productId.HasValue || string.IsNullOrWhiteSpace(unit))
            return new Assessment(null, "NoProduct", "قیمت بدون کالای مشخص و واحد یکسان مقایسه نمی‌شود.", "قیمت مرجع برای کالای مشخص موجود نیست.");
        var rows = purchases.Where(x => x.ProductId == productId && x.Unit == unit && x.Currency == "IRR" &&
            x.PurchasedAt >= now.AddDays(-options.MaximumPriceAgeDays)).OrderByDescending(x => x.PurchasedAt).ToList();
        var supplierRows = rows.Where(x => x.SupplierId == supplierId).ToList();
        if (rows.Count < options.MinimumPriceSampleCount || supplierRows.Count == 0)
            return new Assessment(null, "InsufficientPriceHistory", $"تعداد سوابق هم‌کالا/هم‌واحد {rows.Count} و سوابق این تأمین‌کننده {supplierRows.Count} است؛ حداقل نمونه {options.MinimumPriceSampleCount}.", "قیمت جاری یا سابقهٔ قابل‌مقایسهٔ کافی ثبت نشده است.");
        var sorted = rows.Select(x => x.UnitPrice).OrderBy(x => x).ToArray();
        var median = sorted.Length % 2 == 0 ? (sorted[sorted.Length / 2 - 1] + sorted[sorted.Length / 2]) / 2 : sorted[sorted.Length / 2];
        var latestPrice = supplierRows[0].UnitPrice;
        var score = latestPrice <= median ? 100 - (int)Math.Round((double)((median - latestPrice) / Math.Max(1m, median)) * 25)
            : 100 - (int)Math.Round((double)((latestPrice - median) / Math.Max(1m, median)) * 100);
        score = Math.Clamp(score, 0, 100);
        return new Assessment(score, "HistoricalPrice", $"قیمت آخرین خرید ثبت‌شدهٔ این تأمین‌کننده با میانهٔ {rows.Count} خرید همین کالا/واحد در سازمان مقایسه شد؛ قیمت پیشنهادی فعلی هنوز دریافت نشده است.", $"سابقهٔ قیمت این تأمین‌کننده {latestPrice:0.##} ریال در برابر میانهٔ سازمانی {median:0.##} ریال است.");
    }

    private static HashSet<string> Tokens(string value) => Regex.Split(Normalize(value), @"[^\p{L}\p{N}]+")
        .Where(x => x.Length >= 2 && !StopWords.Contains(x)).ToHashSet(StringComparer.Ordinal);

    private static string Normalize(string? value)
    {
        var text = (value ?? "").ToLowerInvariant().Replace('ي', 'ی').Replace('ك', 'ک').Replace('ۀ', 'ه').Replace('ة', 'ه').Replace('‌', ' ');
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
            else if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
        }
        return Regex.Replace(new string(chars), @"\s+", " ").Trim();
    }

    private sealed record TechnicalResult(int? Score, string Status, bool IsVerified, bool BrandMismatch,
        int? ProductId, string? ProductName, string? ProductUnit, string Evidence);
    private sealed record Assessment(int? Score, string Status, string Evidence, string Blocker);
}
