(() => {
  const baseRender = render;
  const page = document.querySelector('#page');
  let offerSupplierIndex = [];
  const roleLabels = {
    OrgAdmin: 'مدیر سازمان', ProcurementManager: 'مدیر خرید', ProcurementExpert: 'کارشناس خرید',
    TechnicalReviewer: 'بازبین فنی', FinanceManager: 'مدیر مالی', Auditor: 'حسابرس',
    SupplierAdmin: 'مدیر تأمین‌کننده', SupplierUser: 'کاربر تأمین‌کننده', ReadOnly: 'فقط مشاهده'
  };
  const baseShowApp = showApp;
  showApp = function (user) {
    baseShowApp(user);
    document.querySelector('#userRole').textContent = roleLabels[user.orgRole] || user.role || 'کاربر سازمانی';
  };
  if (currentUser) document.querySelector('#userRole').textContent = roleLabels[currentUser.orgRole] || currentUser.role || 'کاربر سازمانی';
  const statusLabels = {
    Issued: 'صادرشده', PartiallyDelivered: 'تحویل بخشی ثبت‌شده', PendingInspection: 'در انتظار بازرسی', Delivered: 'تحویل کامل پذیرفته‌شده', RequiresReplacement: 'نیازمند جایگزینی',
    Accepted: 'پذیرفته‌شده', PartiallyAccepted: 'پذیرش بخشی',
    Rejected: 'مردود', Matched: 'تطبیق‌شده', Mismatch: 'مغایرت مبلغ', Declared: 'اظهارشده',
    VerifiedByBuyer: 'تأیید خریدار', Disputed: 'مورد اختلاف', Stored: 'فایل ذخیره‌شده',
    Submitted: 'در انتظار بررسی', NeedsMoreInformation: 'نیازمند اطلاعات بیشتر', Expired: 'منقضی'
  };
  const status = value => `<span class="tag ${value === 'Matched' || value === 'Accepted' || value === 'VerifiedByBuyer' ? 'green' : value === 'Mismatch' || value === 'Disputed' || value === 'Rejected' ? 'red' : 'amber'}">${esc(statusLabels[value] || value || '—')}</span>`;
  const option = (value, label, selected = false) => `<option value="${esc(value)}" ${selected ? 'selected' : ''}>${esc(label)}</option>`;
  const localDate = () => Jalali.today();
  const role = () => String(currentUser?.orgRole || 'ReadOnly');
  const isAdmin = () => role() === 'OrgAdmin';
  const canProcure = () => isAdmin() || ['ProcurementManager', 'ProcurementExpert'].includes(role());
  const isFinance = () => isAdmin() || role() === 'FinanceManager';
  const isReviewer = () => isAdmin() || ['ProcurementManager', 'TechnicalReviewer', 'Auditor'].includes(role());
  const field = (label, html, full = false) => `<div class="field ${full ? 'full' : ''}"><label>${label}</label>${html}</div>`;
  const button = (action, attrs, label, css = 'secondary small') => `<button type="button" class="${css}" data-action="${action}" ${attrs}>${label}</button>`;

  titles.workflow = 'سفارش، تحویل و فاکتور';
  titles.network = 'موجودی و شبکهٔ تأمین';
  titles.members = 'اعضا و دسترسی';
  document.querySelector('#nav').insertAdjacentHTML('beforeend',
    '<button data-page="workflow">▣ <span>سفارش، تحویل و فاکتور</span></button>' +
    '<button data-page="network">⌘ <span>موجودی و شبکهٔ تأمین</span></button>' +
    '<button data-page="members">♙ <span>اعضا و دسترسی</span></button>');

  render = async function (p) {
    if (p === 'rfqs') page.innerHTML = await rfqPage();
    else if (p === 'offers') page.innerHTML = await offersPage();
    else if (p === 'workflow') page.innerHTML = await workflowPage();
    else if (p === 'network') page.innerHTML = await networkPage();
    else if (p === 'members') page.innerHTML = await memberPage();
    else if (p === 'evidence') page.innerHTML = await trustPage();
    else if (p === 'reports') page.innerHTML = await reportsPage();
    else return baseRender(p);
  };

  async function rfqPage() {
    const [rfqs, requirements, suppliers] = await Promise.all([api('/rfqs'), api('/requirements'), api('/suppliers')]);
    const supplierOptions = suppliers.map(s => option(s.id, s.name)).join('');
    const createForm = canProcure() ? `<div class="panel"><h3>ایجاد RFQ</h3><form data-form="rfq" class="form-grid">
        ${field('عنوان RFQ', '<input name="title" maxlength="180" required>')}
        ${field('درخواست خرید', `<select name="requirementId" required>${requirements.map(r => option(r.id, `${r.title} · ${r.category} · ${r.quantity} ${r.unit}`)).join('')}</select>`, true)}
        ${field('تأمین‌کنندگان دعوت‌شده', `<select name="supplierIds" multiple size="7" required>${supplierOptions}</select><small>برای انتخاب چند تأمین‌کننده از Ctrl یا Command استفاده کنید.</small>`, true)}
        ${field('مهلت پاسخ', `<input name="deadline" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱" value="${localDate()}" required>`)}
        <div class="field full"><button class="primary" ${requirements.length && suppliers.length ? '' : 'disabled'}>ایجاد RFQ و ثبت دعوت‌ها</button></div>
      </form></div>` : '';
    return `<div class="section-head"><div><h2>استعلام قیمت با پیوندهای شناسه‌دار</h2><p>هر RFQ دقیقاً به یک درخواست خرید وصل است و دعوت هر تأمین‌کننده جداگانه ثبت می‌شود؛ پاسخ‌ها با همان دعوت سنجیده می‌شوند.</p></div></div>
      ${createForm}<div class="panel"><h3>استعلام‌ها</h3>${table(['کد','عنوان','درخواست شناسه‌دار','تأمین‌کنندگان دعوت‌شده','پاسخ','مهلت','وضعیت'], rfqs.map(r => `<tr><td><b>${esc(r.code)}</b></td><td>${esc(r.title)}</td><td>${esc(r.requirementTitle)} · #${r.requirementId || '—'}</td><td>${r.invitations.map(i => esc(i.supplierName)).join('، ')}</td><td>${r.invitations.filter(i => i.status === 'Responded').length}/${r.invitations.length}</td><td>${fmt(r.deadline)}</td><td>${esc(r.status)}</td></tr>`))}</div>`;
  }

  async function offersPage() {
    const [offers, rfqs, suppliers, products] = await Promise.all([api('/offers'), api('/rfqs'), api('/suppliers'), api('/products')]);
    const eligibleRfqs = rfqs.filter(r => r.requirementId && new Date(r.deadline) > new Date());
    offerSupplierIndex = suppliers;
    const invitedFor = r => (r.invitedSupplierIds?.length ? r.invitedSupplierIds : suppliers.map(s => s.id));
    const firstInvited = eligibleRfqs.length ? invitedFor(eligibleRfqs[0]) : [];
    const createForm = canProcure() ? `<div class="panel"><h3>ثبت پیشنهاد</h3><form data-form="offer" class="form-grid">
        ${field('RFQ', `<select name="rfqId" required>${eligibleRfqs.map(r => `<option value="${r.id}" data-invited="${invitedFor(r).join(',')}">${esc(r.code + ' · ' + r.title)}</option>`).join('')}</select>`, true)}
        ${field('تأمین‌کنندهٔ دعوت‌شده', `<select name="supplierId" required>${suppliers.filter(s => firstInvited.includes(s.id)).map(s => option(s.id, s.name)).join('')}</select>`)}
        ${field('کالا', `<select name="productId" required>${products.map(p => `<option value="${p.id}" data-unit="${esc(p.unit)}" data-description="${esc(p.technicalDescription || p.name)}">${esc(p.code + ' · ' + p.name)}</option>`).join('')}</select>`)}
        ${field('شرح فنی پیشنهاد', '<textarea name="productDescription" maxlength="1000" required></textarea>', true)}
        ${field('واحد', '<input name="unit" maxlength="60" required>')}
        ${field('قیمت واحد (ریال)', '<input name="unitPrice" type="number" min="0.01" step="0.01" required>')}
        ${field('مقدار قابل تأمین', '<input name="quantity" type="number" min="0.01" step="0.01" required>')}
        ${field('زمان تحویل (روز)', '<input name="deliveryDays" type="number" min="1" required>')}
        ${field('شرایط پرداخت', '<input name="paymentTerms">')}
        ${field('تطابق فنی', '<select name="technicalFit"><option>نیازمند تأیید</option><option>تأییدشده</option><option>عدم تطابق</option></select>')}
        ${field('اعتبار پیشنهاد تا', `<input name="validUntil" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱" value="${localDate()}" required>`)}
        ${field('توضیحات', '<textarea name="notes" maxlength="2000"></textarea>', true)}
        <div class="field full"><button class="primary" ${eligibleRfqs.length && suppliers.length && products.length ? '' : 'disabled'}>ثبت پیشنهاد</button></div>
      </form><p class="panel-sub">پیشنهاد برای RFQهایی پذیرفته می‌شود که تأمین‌کننده در فهرست دعوت‌شده‌ها باشد.</p></div>` : '';
    return `<div class="section-head"><div><h2>پیشنهادهای مرتبط با RFQ و تأمین‌کننده</h2><p>پیشنهاد با شناسهٔ RFQ، تأمین‌کننده و کالا ذخیره می‌شود. نام‌ها فقط برای نمایش و سازگاری ثبت می‌شوند.</p></div></div>
      ${createForm}<div class="panel"><h3>پیشنهادهای ثبت‌شده</h3>${table(['RFQ','تأمین‌کننده','کالا','قیمت','مقدار','تحویل','تطابق','اعتبار'], offers.map(o => `<tr><td>${esc(o.rfqCode)} · #${o.rfqId || '—'}</td><td>${esc(o.supplierName)} · #${o.supplierId || '—'}</td><td>${esc(o.productDescription)}</td><td>${money(o.unitPrice)} / ${esc(o.unit)}</td><td>${o.quantity}</td><td>${o.deliveryDays} روز</td><td>${esc(o.technicalFit)}</td><td>${fmt(o.validUntil)}</td></tr>`))}</div>`;
  }

  async function workflowPage() {
    const [offers, orders] = await Promise.all([api('/offers'), api('/orders')]);
    const ordered = new Map();
    for (const order of orders) ordered.set(order.offerId, (ordered.get(order.offerId) || 0) + Number(order.quantity));
    const usableOffers = offers.filter(x => x.rfqId && x.supplierId && new Date(x.validUntil) > new Date() && x.technicalFit !== 'عدم تطابق' && Number(x.quantity) > (ordered.get(x.id) || 0));
    const offerSelect = usableOffers.length ? usableOffers.map(x => option(x.id, `${x.rfqCode} · ${x.supplierName} · ${x.productDescription} · مانده ${Number(x.quantity) - (ordered.get(x.id) || 0)} ${x.unit}`)).join('') : option('', 'پیشنهاد واجد شرایطی برای سفارش نیست');
    const cards = orders.map(x => {
      const accepted = x.deliveries.reduce((sum, d) => sum + Number(d.acceptedQuantity), 0);
      const pending = x.deliveries.filter(d => d.inspectionStatus === 'PendingInspection').reduce((sum, d) => sum + Number(d.deliveredQuantity), 0);
      const remaining = Math.max(0, Number(x.quantity) - accepted - pending);
      const delivered = x.deliveries.reduce((sum, d) => sum + Number(d.deliveredQuantity), 0);
      return `<div class="panel workflow-order"><div class="panel-head"><div><h3>${esc(x.code)} · ${esc(x.supplierName || 'تأمین‌کننده')}</h3><div class="panel-sub">پیشنهاد ${x.offerId} · درخواست ${x.requirementId} · ${fmt(x.createdAt)} · دریافت تجمعی ${delivered}، پذیرفته ${accepted} از ${x.quantity} ${esc(x.unit)}</div></div>${status(x.status)}</div><p><b>مقدار و قیمت:</b> ${x.quantity} ${esc(x.unit)} × ${money(x.unitPrice)}</p><p><b>دلیل انتخاب:</b> ${esc(x.selectionReason)}</p>
        <div class="workflow-actions">${remaining > 0 && canProcure() ? button('delivery', `data-id="${x.id}" data-max="${remaining}"`, `ثبت رسید تحویل · مانده ${remaining}`) : ''}</div>
        ${x.deliveries.length ? `<h4>رسیدها و بازرسی</h4>${x.deliveries.map(d => `<div class="mini-item workflow-child"><div><b>رسید ${esc(d.reference || `#${d.id}`)}</b><small>${fmt(d.receivedAt)} · ${d.deliveredQuantity} ${esc(x.unit)} · پذیرفته ${d.acceptedQuantity} · مردود ${d.rejectedQuantity}</small></div><div>${status(d.inspectionStatus)} ${d.inspectionStatus === 'PendingInspection' && isReviewer() ? button('inspect', `data-id="${d.id}" data-qty="${d.deliveredQuantity}"`, 'ثبت نتیجه بازرسی') : ''}${Number(d.acceptedQuantity) > 0 && isFinance() ? button('invoice', `data-order="${x.id}" data-delivery="${d.id}" data-qty="${d.acceptedQuantity}" data-price="${x.unitPrice}"`, 'ثبت/تطبیق فاکتور') : ''}</div></div>`).join('')}` : '<p class="panel-sub">هنوز رسید تحویلی ثبت نشده است.</p>'}
        ${x.invoices.length ? `<h4>فاکتورها</h4>${x.invoices.map(i => `<div class="mini-item"><b>${esc(i.invoiceNumber)} · ${i.invoicedQuantity} ${esc(x.unit)}</b><span>${money(i.netAmount)} + ${money(i.taxAmount)} · ${status(i.matchStatus)}</span></div>`).join('')}` : ''}</div>`;
    }).join('') || '<div class="panel empty">سفارشی ثبت نشده است. سفارش از پیشنهاد معتبر صادر می‌شود.</div>';
    const orderForm = canProcure() ? `<div class="panel"><h3>صدور سفارش از پیشنهاد</h3><form data-form="order" class="form-grid">
        ${field('پیشنهاد معتبر', `<select name="offerId" required>${offerSelect}</select>`, true)}
        ${field('مقدار سفارش', '<input name="quantity" type="number" min="0.01" step="0.01" required>')}
        ${field('تاریخ تحویل مورد انتظار', `<input name="expectedDeliveryAt" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱" value="${localDate()}" required>`)}
        ${field('دلیل انتخاب پیشنهاد', '<textarea name="selectionReason" minlength="10" maxlength="2000" required placeholder="مبنای فنی، تجاری و ریسک تصمیم را ثبت کنید."></textarea>', true)}
        <div class="field full"><button class="primary" ${usableOffers.length ? '' : 'disabled'}>ثبت سفارش</button></div>
      </form></div>` : '';
    return `<div class="section-head"><div><h2>چرخهٔ قابل‌حسابرسی خرید</h2><p>پیشنهاد منتخب را با دلیل ثبت کنید، رسید تحویل را با نتیجهٔ بازرسی ببندید و فاکتور را با مقدار پذیرفته‌شده تطبیق دهید.</p></div></div>
      ${orderForm}<div class="workflow-list">${cards}</div><div id="workflowAction"></div>`;
  }

  async function networkPage() {
    const [inventory, relationships, capabilities, suppliers, products, performance] = await Promise.all([
      api('/inventory-snapshots'), api('/supplier-relationships'), api('/supplier-product-capabilities'), api('/suppliers'), api('/products'), api('/supplier-performance')
    ]);
    const supplierOptions = suppliers.map(x => option(x.id, x.name)).join('');
    const productOptions = products.map(x => option(x.id, `${x.code} · ${x.name}`)).join('');
    return `<div class="section-head"><div><h2>موجودی و رابطه‌های تأمین</h2><p>هر مقدار موجودی تاریخ‌دار و دارای منبع است. رابطهٔ تأمین اظهارشده تا زمان بازبینی، رابطهٔ قطعی محسوب نمی‌شود.</p></div></div>
      <div class="panel"><h3>ثبت گزارش موجودی</h3><form data-form="inventory" class="form-grid">
        ${field('تأمین‌کننده', `<select name="supplierId" required>${supplierOptions}</select>`)}
        ${field('کالا', `<select name="productId" required>${productOptions}</select>`)}
        ${field('موجودی فیزیکی', '<input name="quantityOnHand" type="number" min="0" step="0.01" required>')}
        ${field('رزروشده', '<input name="quantityReserved" type="number" min="0" step="0.01" value="0" required>')}
        ${field('مسدود/غیرقابل مصرف', '<input name="quantityBlocked" type="number" min="0" step="0.01" value="0" required>')}
        ${field('زمان گزارش', `<input name="reportedAt" type="text" data-jalali="datetime" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱ ۱۴:۳۰" value="${Jalali.nowDateTime()}" required>`)}
        ${field('روش دریافت', '<select name="sourceType"><option value="SupplierReported">اظهار تأمین‌کننده</option><option value="PhoneConfirmed">تأیید تلفنی</option><option value="DocumentChecked">بررسی سند</option><option value="SiteInspection">بازدید میدانی</option></select>')}
        ${field('مرجع گزارش یا سند', '<input name="sourceReference" maxlength="500" required placeholder="نام پاسخ‌دهنده، شماره سند یا گزارش بازدید">', true)}
        <div class="field full"><button class="primary" ${canProcure() ? '' : 'disabled'}>ثبت snapshot زمان‌دار</button>${canProcure() ? '' : '<small>ثبت موجودی برای نقش خرید فعال است.</small>'}</div>
      </form><p class="panel-sub">وضعیت همهٔ گزارش‌های جدید «اظهارشده» است؛ روش دریافت به‌تنهایی تأیید مستقل ایجاد نمی‌کند.</p></div>
      <div class="panel"><h3>آخرین وضعیت گزارش‌شدهٔ موجودی</h3>${table(['تأمین‌کننده','کالا','فیزیکی','رزرو','مسدود','آزاد','زمان و تازگی','منبع / اعتبار'], inventory.map(x => `<tr><td>${esc(x.supplierName)}</td><td>${esc(x.productName)}</td><td>${x.quantityOnHand}</td><td>${x.quantityReserved}</td><td>${x.quantityBlocked}</td><td><b>${x.availableQuantity}</b></td><td>${fmt(x.reportedAt)} · ${x.ageDays} روز ${x.ageDays > 7 ? '<span class="tag amber">قدیمی</span>' : ''}</td><td>${esc(x.sourceType)} ${status(x.verificationStatus)}</td></tr>`))}</div>
      <div class="panel"><h3>گزارش ظرفیت و زمان تحویل همان کالا</h3><p class="panel-sub">هر گزارش در همین سازمان ثبت می‌شود. گزارش جدید پس از ثبت اظهارشده است و بازبین دیگری باید مقدار و زمان تحویل را تأیید کند.</p><form data-form="supplier-capability" class="form-grid">
        ${field('تأمین‌کننده', `<select name="supplierId" required>${supplierOptions}</select>`)}
        ${field('کالای کاتالوگ سازمان', `<select name="productId" required>${productOptions}</select>`)}
        ${field('ظرفیت قابل عرضه', '<input name="availableQuantity" type="number" min="0" step="0.01" required>')}
        ${field('واحد', '<input name="unit" maxlength="60" required>')}
        ${field('زمان تحویل (روز)', '<input name="leadTimeDays" type="number" min="1" max="3650" required>')}
        ${field('مرجع گزارش', '<input name="sourceReference" maxlength="500" required placeholder="شناسه پاسخ، سند، قرارداد یا بازرسی">', true)}
        <div class="field full"><button class="primary" ${canProcure() ? '' : 'disabled'}>ثبت گزارش ظرفیت</button>${canProcure() ? '' : '<small>ثبت گزارش برای نقش خرید فعال است.</small>'}</div>
      </form>${table(['تأمین‌کننده','کالا','ظرفیت','تحویل','زمان گزارش','منبع و وضعیت','بازبین / دامنه','عملیات'], capabilities.map(x => `<tr><td>${esc(x.supplierName)}</td><td>${esc(x.productName)}</td><td>${x.availableQuantity} ${esc(x.unit)}</td><td>${x.leadTimeDays} روز</td><td>${fmt(x.reportedAt)}</td><td>${esc(x.sourceReference)} ${status(x.status)}</td><td>${esc(x.reviewedBy || '—')}<small>${esc(x.reviewScope || '')}</small></td><td>${x.status === 'Declared' && isReviewer() ? button('capability-review', `data-id="${x.id}"`, 'بررسی') : ''}</td></tr>`, 'گزارش ظرفیت ثبت نشده است.'))}</div>
      <div class="panel"><h3>ثبت رابطهٔ بالادستی یا کانال تأمین</h3><form data-form="relationship" class="form-grid">
        ${field('طرف اول رابطه', `<select name="fromSupplierId" required>${supplierOptions}</select>`)}
        ${field('نوع رابطه', '<select name="relationshipType"><option value="UpstreamSupplier">تأمین‌کنندهٔ بالادستی</option><option value="Manufacturer">تولیدکننده</option><option value="Distributor">توزیع‌کننده</option><option value="Subcontractor">پیمانکار فرعی</option><option value="Customer">مشتری</option></select>')}
        ${field('طرف دوم رابطه', `<select name="toSupplierId" required>${supplierOptions}</select>`)}
        ${field('کالای مرتبط (اختیاری)', `<select name="productId"><option value="">همهٔ کالاها / نامشخص</option>${productOptions}</select>`)}
        ${field('درجه اطمینان', '<input name="confidencePercent" type="number" min="0" max="100" value="50" required>')}
        ${field('اعتبار تا', '<input name="validUntil" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱">')}
        ${field('منبع رابطه', '<input name="sourceReference" maxlength="500" required placeholder="قرارداد، اظهار طرفین، سند یا مصاحبه">', true)}
        <div class="field full"><button class="primary" ${canProcure() ? '' : 'disabled'}>ثبت به‌عنوان اظهارشده</button>${canProcure() ? '' : '<small>ثبت رابطه برای نقش خرید فعال است.</small>'}</div>
      </form></div><div class="panel"><h3>رابطه‌های ثبت‌شده</h3>${table(['از','نوع','به','کالا','اطمینان','وضعیت و منبع','اعتبار','عملیات'], relationships.map(x => `<tr><td>${esc(x.fromSupplierName)}</td><td>${esc(x.relationshipType)}</td><td>${esc(x.toSupplierName)}</td><td>${esc(x.productId ? products.find(p => p.id === x.productId)?.name || '—' : 'همه')}</td><td>${x.confidencePercent}٪</td><td>${status(x.status)}<small>${esc(x.reviewScope || x.sourceReference)}</small></td><td>${fmt(x.validUntil)}</td><td>${x.status === 'Declared' && isReviewer() ? button('relationship-review', `data-id="${x.id}"`, 'بررسی') : ''}</td></tr>`))}</div>
      <div class="panel"><h3>عملکرد مشاهده‌شده در معاملات این سازمان</h3><p class="panel-sub">این ارقام فقط از سفارش‌ها و دعوت‌هایی محاسبه می‌شوند که در اتوبان ثبت شده‌اند؛ امتیاز اعتبار عمومی یا ارزیابی خارج از این سازمان نیستند.</p>${table(['تأمین‌کننده','سفارش','تکمیل‌شده','دعوت / پاسخ RFQ','نرخ تحویل به‌موقع','روز از سفارش تا پذیرش','فاکتور دارای مغایرت'], performance.suppliers.map(x => `<tr><td>${esc(x.supplierName)}</td><td>${x.orderCount}</td><td>${x.completedOrders}</td><td>${x.rfqInvitations} / ${x.rfqResponses}</td><td>${x.onTimeRate === null ? '—' : x.onTimeRate + '٪'} (${x.onTimeCompletedOrders})</td><td>${x.averageOrderToAcceptedDays ?? '—'}</td><td>${x.invoiceMismatches}</td></tr>`))}</div><div id="networkAction"></div>`;
  }

  async function trustPage() {
    const [claims, suppliers, legacy] = await Promise.all([api('/evidence-claims'), api('/suppliers'), api('/evidence')]);
    return `<div class="section-head"><div><h2>ادعا، سند و بازبینی</h2><p>ادعا، منبع، مدرک، انقضا و تصمیم بازبین جدا ثبت می‌شوند. بارگذاری به ذخیرهٔ محدود در پایگاه داده انجام می‌شود؛ نوع فایل با امضای محتوا کنترل می‌شود.</p></div></div>
      <div class="panel"><h3>ثبت ادعای تأمین‌کننده</h3><form data-form="claim" class="form-grid">
        ${field('تأمین‌کننده', `<select name="supplierId" required>${suppliers.map(s => option(s.id, s.name)).join('')}</select>`)}
        ${field('نوع ادعا', '<select name="claimType"><option value="Capability">توانمندی</option><option value="Certification">گواهی</option><option value="Capacity">ظرفیت</option><option value="Quality">کیفیت</option><option value="Compliance">انطباق</option></select>')}
        ${field('موضوع', '<input name="subject" maxlength="240" required>')}
        ${field('مقدار/شرح ادعا', '<textarea name="value" maxlength="2000" required></textarea>', true)}
        ${field('واحد', '<input name="unit" maxlength="60">')}
        ${field('نوع منبع', '<select name="sourceType"><option value="SelfDeclared">اظهار تأمین‌کننده</option><option value="BuyerReported">گزارش خریدار</option><option value="OfficialRegistry">مرجع رسمی</option><option value="IndependentInspection">بازرسی مستقل</option><option value="TransactionEvidence">شاهد معامله</option></select>')}
        ${field('نام/شناسه منبع', '<input name="sourceName" maxlength="180">')}
        ${field('ارجاع منبع', '<input name="sourceReference" maxlength="500">')}
        ${field('معتبر از', '<input name="validFrom" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱">')}
        ${field('معتبر تا', '<input name="validUntil" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱">')}
        <div class="field full"><button class="primary" ${canProcure() ? '' : 'disabled'}>ثبت ادعای در انتظار بررسی</button>${canProcure() ? '' : '<small>ثبت ادعا برای نقش خرید فعال است.</small>'}</div>
      </form></div><div class="panel"><h3>ادعاهای جدید</h3>${table(['تأمین‌کننده','موضوع','مقدار','منبع','وضعیت/اعتبار','ثبت','عملیات'], claims.map(c => `<tr><td><b>${esc(suppliers.find(s => s.id === c.supplierId)?.name || `تأمین‌کننده ${c.supplierId}`)}</b></td><td>${esc(c.claimType)} · ${esc(c.subject)}</td><td>${esc(c.value)} ${esc(c.unit || '')}</td><td>${esc(c.sourceType)} · ${esc(c.sourceName || c.sourceReference || '—')}</td><td>${status(c.status)}${c.validUntil ? `<small>تا ${fmt(c.validUntil)} ${new Date(c.validUntil) < new Date() ? status('Expired') : ''}</small>` : ''}</td><td>${fmt(c.createdAt)}</td><td>${button('claim-detail', `data-id="${c.id}"`, 'مدارک / بررسی')}</td></tr>`))}</div>
      <div class="panel"><h3>سوابق قدیمی شواهد</h3><p class="panel-sub">این رکوردهای نسخهٔ قدیمی در جریان جدید ادعا و سند خودکار تأیید نمی‌شوند.</p>${table(['تأمین‌کننده','ادعا','منبع','وضعیت','یادداشت'], legacy.map(x => `<tr><td>${esc(x.supplierName)}</td><td>${esc(x.claim)}</td><td>${esc(x.source)}</td><td>${status(x.status)}</td><td>${esc(x.notes)}</td></tr>`))}</div><div id="trustAction"></div>`;
  }

  async function memberPage() {
    try {
      const result = await api('/organization/members');
      return `<div class="section-head"><div><h2>نقش‌های سازمان</h2><p>مجوز هر عملیات در سرور و بر اساس عضویت فعال سازمان بررسی می‌شود. دسترسی آخرین مدیر فعال قابل حذف نیست.</p></div></div>
        <div class="panel">${table(['نام کاربری','کاربر','نقش','عضویت','عملیات'], result.members.map(m => `<tr><td>${esc(m.username)}</td><td>${esc(m.fullName)}</td><td><select data-role-user="${m.userId}">${result.supportedRoles.map(code => option(code, roleLabels[code] || code, code === m.roleCode)).join('')}</select></td><td><span class="tag ${m.isActive ? 'green' : 'red'}">${m.isActive ? 'فعال' : 'غیرفعال'}</span></td><td><button class="secondary small" data-action="save-role" data-id="${m.userId}">ذخیره نقش</button> <button class="secondary small" data-action="toggle-member" data-id="${m.userId}" data-active="${m.isActive}">${m.isActive ? 'غیرفعال‌کردن' : 'فعال‌کردن'}</button></td></tr>`))}</div>`;
    } catch (error) {
      return `<div class="panel"><h2>مدیریت اعضا</h2><p>این بخش فقط برای مدیر فعال سازمان در دسترس است.</p><p class="error">${esc(error.message)}</p></div>`;
    }
  }

  async function reportsPage() {
    const [d, audit, performance] = await Promise.all([api('/reports'), api('/audit-events'), api('/supplier-performance')]);
    const metrics = [
      ['درخواست خرید', d.requirements], ['RFQ', d.rfqs], ['پیشنهاد', d.offers], ['سفارش', d.purchaseOrders],
      ['خرید پذیرفته‌شده', d.completedPurchases], ['ارزش خرید ثبت‌شده', money(d.confirmedPurchaseValue)],
      ['رسیدهای پذیرفته‌شده', d.acceptedDeliveryQuantity], ['فاکتور دارای مغایرت', d.mismatchedInvoices],
      ['snapshot تازه‌تر از ۷ روز', d.currentInventorySnapshots], ['snapshot منقضی/قدیمی', d.staleInventorySnapshots],
      ['رابطهٔ تأییدشده توسط خریدار', d.buyerVerifiedRelationships], ['ادعای دارای سند', d.evidenceDocumentCoverage === null ? '—' : `${d.evidenceDocumentCoverage}٪`]
    ];
    const entityNames = { PurchaseRequirement: 'درخواست خرید', Rfq: 'RFQ', Offer: 'پیشنهاد', PurchaseOrder: 'سفارش', DeliveryReceipt: 'رسید تحویل', PurchaseInvoice: 'فاکتور', InventorySnapshot: 'گزارش موجودی', SupplierRelationship: 'رابطه تأمین', EvidenceClaim: 'ادعای شواهد', EvidenceDocument: 'سند شواهد', UserOrganizationMembership: 'عضویت سازمان' };
    return `<div class="section-head"><div><h2>گزارش عملکرد و شواهد</h2><p>شاخص‌ها فقط از رخدادهای ثبت‌شده در این سازمان محاسبه می‌شوند؛ پوشش سند، اصالت فایل و ارزش خرید ثبت‌شده، صرفه‌جویی را به‌تنهایی اثبات نمی‌کنند.</p></div></div>
      <div class="grid report-grid">${metrics.map(x => `<div class="report-box"><strong>${esc(x[1])}</strong><span>${esc(x[0])}</span></div>`).join('')}</div>
      <div class="panel"><h3>عملکرد عملیاتی مشاهده‌شدهٔ تأمین‌کنندگان</h3>${table(['تأمین‌کننده','سفارش','تکمیل‌شده','دعوت / پاسخ','نرخ تحویل به‌موقع','میانگین روز تا پذیرش','مغایرت فاکتور'], performance.suppliers.map(x => `<tr><td>${esc(x.supplierName)}</td><td>${x.orderCount}</td><td>${x.completedOrders}</td><td>${x.rfqInvitations} / ${x.rfqResponses}</td><td>${x.onTimeRate === null ? '—' : `${x.onTimeRate}٪ · ${x.onTimeCompletedOrders}`}</td><td>${x.averageOrderToAcceptedDays ?? '—'}</td><td>${x.invoiceMismatches}</td></tr>`))}</div>
      <div class="panel"><h3>رخدادهای حسابرسی اخیر</h3>${table(['زمان','موجودیت','عملیات','کاربر'], audit.map(x => `<tr><td>${fmt(x.occurredAt)}</td><td>${esc(entityNames[x.entityType] || x.entityType)}</td><td>${esc(x.action)}</td><td>${esc(x.actor)}</td></tr>`))}</div>`;
  }

  async function showClaim(id) {
    const detail = await api(`/evidence-claims/${id}`);
    const docs = detail.documents.map(d => `<div class="mini-item"><div><b>${esc(d.originalFileName)}</b><small>${esc(d.mediaType)} · ${Math.round(d.fileSizeBytes / 1024)} KB · SHA-256 ${esc(d.sha256)}</small><small>صادرکننده: ${esc(d.issuer || '—')} · اعتبار تا: ${fmt(d.expiresAt)}</small></div><div>${status(d.status)} <a class="secondary small" target="_blank" rel="noopener" href="/api/evidence-claims/${id}/documents/${d.id}/download">دریافت فایل</a></div></div>`).join('') || '<p class="panel-sub">فایلی بارگذاری نشده است.</p>';
    const reviews = detail.reviews.map(r => `<div class="mini-item"><b>${esc(r.reviewer)} · ${status(r.decision)}</b><span>${esc(r.verificationScope)} · ${fmt(r.reviewedAt)}<small>${esc(r.notes)}</small></span></div>`).join('') || '<p class="panel-sub">تصمیم بازبین ثبت نشده است.</p>';
    document.querySelector('#trustAction').innerHTML = `<div class="panel"><div class="panel-head"><h3>جزئیات ادعای ${esc(detail.claim.subject)}</h3><button type="button" class="ghost" data-action="clear-trust">بستن</button></div><p>${esc(detail.claim.value)} · ${status(detail.claim.status)}</p><h4>اسناد</h4>${docs}<form data-form="upload" data-id="${id}" class="form-grid">
      ${field('فایل PDF یا تصویر حداکثر ۱۰ مگابایت', '<input name="file" type="file" accept="application/pdf,image/png,image/jpeg" required>', true)}
      ${field('صادرکننده', '<input name="issuer" maxlength="180">')}${field('تاریخ صدور', '<input name="issuedAt" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱">')}${field('تاریخ انقضا', '<input name="expiresAt" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱">')}
      <div class="field full"><button class="primary" ${canProcure() ? '' : 'disabled'}>ذخیرهٔ فایل</button>${canProcure() ? '' : '<small>بارگذاری سند برای نقش خرید فعال است.</small>'}</div></form><h4>تصمیم‌های بازبینی</h4>${reviews}
      ${isReviewer() ? `<form data-form="claim-review" data-id="${id}" class="form-grid">${field('تصمیم', '<select name="decision"><option value="VerifiedByBuyer">تأیید خریدار</option><option value="NeedsMoreInformation">نیازمند اطلاعات بیشتر</option><option value="Disputed">مورد اختلاف</option><option value="Rejected">ردشده</option></select>')}${field('دامنهٔ دقیق بررسی', '<input name="scope" maxlength="500" required placeholder="این تصمیم دقیقاً چه چیزی را تأیید می‌کند؟">')}${field('یادداشت', '<textarea name="notes" maxlength="2000"></textarea>', true)}<div class="field full"><button class="primary">ثبت تصمیم بازبینی</button></div></form>` : ''}</div>`;
    document.querySelector('#trustAction').scrollIntoView({ behavior: 'smooth', block: 'start' });
  }

  function showWorkflowAction(html) { document.querySelector('#workflowAction').innerHTML = html; document.querySelector('#workflowAction').scrollIntoView({ behavior: 'smooth', block: 'start' }); }
  function showNetworkAction(html) { document.querySelector('#networkAction').innerHTML = html; document.querySelector('#networkAction').scrollIntoView({ behavior: 'smooth', block: 'start' }); }

  page.addEventListener('click', async event => {
    const control = event.target.closest('[data-action]');
    if (!control) return;
    const id = Number(control.dataset.id);
    try {
      if (control.dataset.action === 'delivery') showWorkflowAction(`<div class="panel"><h3>ثبت رسید تحویل سفارش</h3><form data-form="delivery" data-id="${id}" class="form-grid">${field('مقدار تحویل‌شده · مانده قابل دریافت', `<input name="deliveredQuantity" type="number" min="0.01" max="${control.dataset.max}" step="0.01" required>`) }${field('تاریخ دریافت', `<input name="receivedAt" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱" value="${localDate()}" required>`)}${field('شماره رسید', '<input name="reference" maxlength="180">')}${field('یادداشت دریافت', '<textarea name="notes" maxlength="2000"></textarea>', true)}<div class="field full"><button class="primary">ثبت رسید در انتظار بازرسی</button></div></form></div>`);
      else if (control.dataset.action === 'inspect') {
        const qty = Number(control.dataset.qty);
        showWorkflowAction(`<div class="panel"><h3>بازرسی رسید تحویل</h3><p>مقدار تحویل‌شده: ${qty}</p><form data-form="inspection" data-id="${id}" class="form-grid">${field('مقدار پذیرفته‌شده', `<input name="acceptedQuantity" type="number" min="0" max="${qty}" step="0.01" value="${qty}" required>`)}${field('مقدار مردود', `<input name="rejectedQuantity" type="number" min="0" max="${qty}" step="0.01" value="0" required>`)}<div class="field full"><button class="primary">ثبت نتیجه بازرسی</button></div></form></div>`);
      } else if (control.dataset.action === 'invoice') {
        const qty = Number(control.dataset.qty), price = Number(control.dataset.price);
        showWorkflowAction(`<div class="panel"><h3>ثبت و تطبیق فاکتور با سفارش و رسید</h3><p>مقدار پذیرفته‌شده ${qty} · مبلغ خالص مورد انتظار ${money(qty * price)}</p><form data-form="invoice" data-id="${control.dataset.order}" data-delivery="${control.dataset.delivery}" class="form-grid">${field('شماره فاکتور', '<input name="invoiceNumber" maxlength="120" required>')}${field('تاریخ فاکتور', `<input name="invoiceDate" type="text" data-jalali="date" inputmode="numeric" placeholder="۱۴۰۵/۰۱/۰۱" value="${localDate()}" required>`)}${field('مقدار این فاکتور', `<input name="invoicedQuantity" type="number" min="0.01" max="${qty}" step="0.01" value="${qty}" required>`)}${field('مبلغ خالص (ریال)', `<input name="netAmount" type="number" min="0" step="0.01" value="${(qty * price).toFixed(2)}" required>`)}${field('مالیات و عوارض (ریال)', '<input name="taxAmount" type="number" min="0" step="0.01" value="0" required>')}${field('یادداشت', '<textarea name="notes" maxlength="2000"></textarea>', true)}<div class="field full"><button class="primary">ثبت فاکتور و محاسبهٔ تطبیق</button></div></form></div>`);
      } else if (control.dataset.action === 'relationship-review') {
        showNetworkAction(`<div class="panel"><h3>بازبینی رابطهٔ تأمین</h3><form data-form="relationship-review" data-id="${id}" class="form-grid">${field('تصمیم', '<select name="decision"><option value="VerifiedByBuyer">تأییدشده توسط خریدار</option><option value="Disputed">مورد اختلاف</option><option value="Rejected">ردشده</option></select>')}${field('محدوده و مبنای بررسی', '<textarea name="scope" maxlength="500" required></textarea>', true)}<div class="field full"><button class="primary">ثبت بازبینی</button></div></form></div>`);
      } else if (control.dataset.action === 'capability-review') {
        showNetworkAction(`<div class="panel"><h3>بازبینی ظرفیت و زمان تحویل</h3><form data-form="supplier-capability-review" data-id="${id}" class="form-grid">${field('تصمیم', '<select name="decision"><option value="VerifiedByBuyer">تأیید توسط خریدار</option><option value="Rejected">رد گزارش</option></select>')}${field('دامنه و مبنای بررسی', '<textarea name="scope" maxlength="500" required placeholder="مقدار، کالا و مرجع بررسی‌شده را مشخص کنید"></textarea>', true)}<div class="field full"><button class="primary">ثبت بازبینی</button></div></form></div>`);
      } else if (control.dataset.action === 'claim-detail') await showClaim(id);
      else if (control.dataset.action === 'clear-trust') document.querySelector('#trustAction').innerHTML = '';
      else if (control.dataset.action === 'save-role' || control.dataset.action === 'toggle-member') {
        const select = document.querySelector(`[data-role-user="${id}"]`);
        const active = control.dataset.action === 'toggle-member' ? control.dataset.active !== 'true' : undefined;
        const body = { roleCode: select.value, ...(active === undefined ? {} : { isActive: active }) };
        await api(`/organization/members/${id}`, { method: 'PUT', body: JSON.stringify(body) });
        toast('نقش و وضعیت عضویت ذخیره شد.'); await render('members');
      }
    } catch (error) { toast(error.message); }
  });

  page.addEventListener('change', event => {
    const capabilityProduct = event.target.closest('form[data-form="supplier-capability"] select[name="productId"]');
    if (capabilityProduct) {
      const chosen = capabilityProduct.selectedOptions[0];
      capabilityProduct.form.querySelector('[name="unit"]').value = chosen?.dataset.unit || '';
    }
    const rfqSelect = event.target.closest('form[data-form="offer"] select[name="rfqId"]');
    if (rfqSelect) {
      const ids = rfqSelect.selectedOptions[0]?.dataset.invited?.split(',').map(Number) || [];
      const supplierSelect = rfqSelect.form.querySelector('[name="supplierId"]');
      supplierSelect.innerHTML = offerSupplierIndex.filter(s => ids.includes(s.id)).map(s => option(s.id, s.name)).join('');
    }
    const select = event.target.closest('form[data-form="offer"] select[name="productId"]');
    if (!select) return;
    const chosen = select.selectedOptions[0];
    const form = select.form;
    form.querySelector('[name="unit"]').value = chosen.dataset.unit || '';
    form.querySelector('[name="productDescription"]').value = chosen.dataset.description || '';
  });

  page.addEventListener('submit', async event => {
    const form = event.target.closest('form[data-form]');
    if (!form) return;
    event.preventDefault();
    const values = Object.fromEntries(new FormData(form).entries());
    const type = form.dataset.form;
    const toIso = (key, endOfDay = false) => values[key] ? Jalali.toIso(values[key], endOfDay, key === 'reportedAt') : null;
    const toEndOfDayIso = key => toIso(key, true);
    try {
      if (type === 'order') await api('/orders', { method: 'POST', body: JSON.stringify({ offerId: Number(values.offerId), quantity: Number(values.quantity), expectedDeliveryAt: toIso('expectedDeliveryAt'), selectionReason: values.selectionReason }) });
      else if (type === 'delivery') await api(`/orders/${form.dataset.id}/deliveries`, { method: 'POST', body: JSON.stringify({ deliveredQuantity: Number(values.deliveredQuantity), receivedAt: toIso('receivedAt'), reference: values.reference, notes: values.notes }) });
      else if (type === 'inspection') await api(`/deliveries/${form.dataset.id}/inspection`, { method: 'POST', body: JSON.stringify({ acceptedQuantity: Number(values.acceptedQuantity), rejectedQuantity: Number(values.rejectedQuantity) }) });
      else if (type === 'invoice') await api(`/orders/${form.dataset.id}/invoices`, { method: 'POST', body: JSON.stringify({ deliveryReceiptId: Number(form.dataset.delivery), invoiceNumber: values.invoiceNumber, invoiceDate: toIso('invoiceDate'), invoicedQuantity: Number(values.invoicedQuantity), netAmount: Number(values.netAmount), taxAmount: Number(values.taxAmount), notes: values.notes }) });
      else if (type === 'rfq') {
        const supplierIds = [...form.querySelector('[name="supplierIds"]').selectedOptions].map(x => Number(x.value));
        const requirementId = Number(values.requirementId);
        const requirement = await api('/requirements');
        const selectedRequirement = requirement.find(x => x.id === requirementId);
        await api('/rfqs', { method: 'POST', body: JSON.stringify({ title: values.title, requirementId, requirementTitle: selectedRequirement?.title || '', invitedSupplierIds: supplierIds, deadline: toEndOfDayIso('deadline') }) });
      }
      else if (type === 'offer') {
        const rfqs = await api('/rfqs'), suppliers = await api('/suppliers');
        const rfq = rfqs.find(x => x.id === Number(values.rfqId)), supplier = suppliers.find(x => x.id === Number(values.supplierId));
        await api('/offers', { method: 'POST', body: JSON.stringify({ rfqId: Number(values.rfqId), rfqCode: rfq?.code || '', supplierId: Number(values.supplierId), supplierName: supplier?.name || '', productId: Number(values.productId), productDescription: values.productDescription, unit: values.unit, unitPrice: Number(values.unitPrice), quantity: Number(values.quantity), deliveryDays: Number(values.deliveryDays), paymentTerms: values.paymentTerms, technicalFit: values.technicalFit, validUntil: toEndOfDayIso('validUntil'), notes: values.notes }) });
      }
      else if (type === 'inventory') await api('/inventory-snapshots', { method: 'POST', body: JSON.stringify({ supplierId: Number(values.supplierId), productId: Number(values.productId), quantityOnHand: Number(values.quantityOnHand), quantityReserved: Number(values.quantityReserved), quantityBlocked: Number(values.quantityBlocked), reportedAt: toIso('reportedAt'), sourceType: values.sourceType, sourceReference: values.sourceReference }) });
      else if (type === 'supplier-capability') await api('/supplier-product-capabilities', { method: 'POST', body: JSON.stringify({ supplierId: Number(values.supplierId), productId: Number(values.productId), availableQuantity: Number(values.availableQuantity), unit: values.unit, leadTimeDays: Number(values.leadTimeDays), sourceReference: values.sourceReference }) });
      else if (type === 'supplier-capability-review') await api(`/supplier-product-capabilities/${form.dataset.id}/review`, { method: 'POST', body: JSON.stringify({ decision: values.decision, scope: values.scope }) });
      else if (type === 'relationship') await api('/supplier-relationships', { method: 'POST', body: JSON.stringify({ fromSupplierId: Number(values.fromSupplierId), toSupplierId: Number(values.toSupplierId), productId: values.productId ? Number(values.productId) : null, relationshipType: values.relationshipType, sourceReference: values.sourceReference, confidencePercent: Number(values.confidencePercent), validUntil: toIso('validUntil') }) });
      else if (type === 'relationship-review') await api(`/supplier-relationships/${form.dataset.id}/review`, { method: 'POST', body: JSON.stringify({ decision: values.decision, scope: values.scope }) });
      else if (type === 'claim') await api('/evidence-claims', { method: 'POST', body: JSON.stringify({ supplierId: Number(values.supplierId), claimType: values.claimType, subject: values.subject, value: values.value, unit: values.unit, sourceType: values.sourceType, sourceName: values.sourceName, sourceReference: values.sourceReference, validFrom: toIso('validFrom'), validUntil: toEndOfDayIso('validUntil') }) });
      else if (type === 'claim-review') await api(`/evidence-claims/${form.dataset.id}/reviews`, { method: 'POST', body: JSON.stringify({ decision: values.decision, scope: values.scope, notes: values.notes }) });
      else if (type === 'upload') {
        const body = new FormData(form);
        for (const key of ['issuedAt', 'expiresAt']) if (body.get(key)) body.set(key, Jalali.toIso(body.get(key), key === 'expiresAt'));
        const response = await fetch(`/api/evidence-claims/${form.dataset.id}/documents`, { method: 'POST', body });
        if (!response.ok) { const result = await response.json().catch(() => ({})); throw Error(result.message || 'ذخیرهٔ فایل انجام نشد.'); }
      }
      toast('اطلاعات با موفقیت ثبت شد.'); await render(currentPage);
      if (type === 'claim-review' || type === 'upload') await showClaim(Number(form.dataset.id));
    } catch (error) { toast(error.message); }
  });
})();
