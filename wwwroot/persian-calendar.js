(() => {
  const tehran = 'Asia/Tehran';
  const persianPartsFormatter = new Intl.DateTimeFormat('en-US-u-ca-persian-nu-latn', {
    timeZone: tehran, year: 'numeric', month: 'numeric', day: 'numeric'
  });
  const persianDisplayFormatter = new Intl.DateTimeFormat('fa-IR-u-ca-persian-nu-arabext', {
    timeZone: tehran, year: 'numeric', month: '2-digit', day: '2-digit'
  });
  const tehranTimeFormatter = new Intl.DateTimeFormat('en-US-u-ca-gregory-nu-latn', {
    timeZone: tehran, year: 'numeric', month: 'numeric', day: 'numeric',
    hour: '2-digit', minute: '2-digit', hourCycle: 'h23'
  });
  const pad = value => String(value).padStart(2, '0');

  function parts(formatter, date) {
    return Object.fromEntries(formatter.formatToParts(date).filter(x => x.type !== 'literal').map(x => [x.type, Number(x.value)]));
  }

  function jalaliParts(date) {
    const value = date instanceof Date ? date : new Date(date);
    if (Number.isNaN(value.getTime())) return null;
    return parts(persianPartsFormatter, value);
  }

  function normalizeDigits(value) {
    return String(value ?? '').replace(/[۰-۹]/g, digit => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(digit)))
      .replace(/[٠-٩]/g, digit => String('٠١٢٣٤٥٦٧٨٩'.indexOf(digit))).trim();
  }

  function parseJalali(value, allowTime = false) {
    const normalized = normalizeDigits(value).replace(/[.\-]/g, '/');
    const pattern = allowTime
      ? /^(\d{4})\/(\d{1,2})\/(\d{1,2})(?:[ T](\d{1,2}):(\d{2}))?$/
      : /^(\d{4})\/(\d{1,2})\/(\d{1,2})$/;
    const match = normalized.match(pattern);
    if (!match) return null;
    const result = { year: Number(match[1]), month: Number(match[2]), day: Number(match[3]), hour: Number(match[4] || 12), minute: Number(match[5] || 0) };
    if (result.year < 1200 || result.year > 1600 || result.month < 1 || result.month > 12 || result.day < 1 || result.day > 31 || result.hour > 23 || result.minute > 59) return null;
    const gregorian = jalaliToGregorian(result.year, result.month, result.day);
    return gregorian ? { ...result, ...gregorian } : null;
  }

  function compare(a, b) {
    return a.year - b.year || a.month - b.month || a.day - b.day;
  }

  function jalaliToGregorian(year, month, day) {
    let low = Date.UTC(year + 620, 0, 1) / 86400000;
    let high = Date.UTC(year + 623, 0, 1) / 86400000;
    const target = { year, month, day };
    while (low <= high) {
      const middle = Math.floor((low + high) / 2);
      const date = new Date(middle * 86400000);
      const actual = parts(persianPartsFormatter, date);
      const order = compare(actual, target);
      if (order === 0) return { gregorianYear: date.getUTCFullYear(), gregorianMonth: date.getUTCMonth() + 1, gregorianDay: date.getUTCDate() };
      if (order < 0) low = middle + 1;
      else high = middle - 1;
    }
    return null;
  }

  function tehranOffset(date) {
    const values = parts(tehranTimeFormatter, date);
    const zonedAsUtc = Date.UTC(values.year, values.month - 1, values.day, values.hour, values.minute);
    return zonedAsUtc - Math.floor(date.getTime() / 60000) * 60000;
  }

  function wallTimeToInstant(year, month, day, hour, minute) {
    const desiredUtc = Date.UTC(year, month - 1, day, hour, minute);
    let guess = desiredUtc;
    for (let count = 0; count < 3; count++) guess = desiredUtc - tehranOffset(new Date(guess));
    return new Date(guess);
  }

  function toIso(value, endOfDay = false, includeTime = false) {
    const parsed = parseJalali(value, includeTime);
    if (!parsed) return null;
    const hour = endOfDay ? 23 : includeTime ? parsed.hour : 12;
    const minute = endOfDay ? 59 : includeTime ? parsed.minute : 0;
    const date = wallTimeToInstant(parsed.gregorianYear, parsed.gregorianMonth, parsed.gregorianDay, hour, minute);
    if (endOfDay) date.setUTCSeconds(59, 0);
    return date.toISOString();
  }

  function today() {
    const date = jalaliParts(new Date());
    return `${date.year}/${pad(date.month)}/${pad(date.day)}`;
  }

  function nowDateTime() {
    const now = new Date();
    const date = jalaliParts(now);
    const time = parts(tehranTimeFormatter, now);
    return `${date.year}/${pad(date.month)}/${pad(date.day)} ${pad(time.hour)}:${pad(time.minute)}`;
  }

  function format(value) {
    if (!value) return '—';
    const text = String(value);
    const hasZone = /(?:z|[+-]\d{2}:?\d{2})$/i.test(text);
    const date = value instanceof Date ? value : new Date(hasZone ? text : `${text}Z`);
    return Number.isNaN(date.getTime()) ? '—' : persianDisplayFormatter.format(date);
  }

  document.addEventListener('input', event => {
    const input = event.target.closest?.('[data-jalali]');
    if (!input) return;
    const isDateTime = input.dataset.jalali === 'datetime';
    const invalid = input.value && !parseJalali(input.value, isDateTime);
    input.setCustomValidity(invalid ? 'تاریخ شمسی معتبر را به صورت سال/ماه/روز وارد کنید.' : '');
  });
  document.addEventListener('focusout', event => {
    const input = event.target.closest?.('[data-jalali]');
    if (!input || !input.value) return;
    const isDateTime = input.dataset.jalali === 'datetime';
    const parsed = parseJalali(input.value, isDateTime);
    if (!parsed) {
      input.setCustomValidity('تاریخ شمسی معتبر را به صورت سال/ماه/روز وارد کنید.');
      return;
    }
    input.value = `${parsed.year}/${pad(parsed.month)}/${pad(parsed.day)}${isDateTime ? ` ${pad(parsed.hour)}:${pad(parsed.minute)}` : ''}`;
    input.setCustomValidity('');
  }, true);

  window.Jalali = { format, today, nowDateTime, toIso, parse: parseJalali };
})();
