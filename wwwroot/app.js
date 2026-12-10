// KolayPOS - Sade & Mobil Uyumlu Tek Sayfa Uygulama
const state = {
    view: 'tables',
    tableFilter: 'all',
    kitchenStation: 'Tümü',
    selectedCategory: 'Tümü',
    selectedTable: null,
    isQuickSale: false,
    quickSaleOrderId: null,
    isCustomerMode: false,
    soundEnabled: localStorage.getItem('kolaypos_sound') !== '0',
    settings: {},
    tables: [],
    menu: [],
    allMenu: [],
    openOrders: [],
    kitchenOrders: [],
    draftItems: [], // { menuItemId, name, category, station, unitPrice, quantity, note }
    draftSelfService: false,
    draftDiscountType: 'percent',
    draftDiscountValue: 10,
    editingNoteIndex: null,
    editingMenuItemId: 0,
    networkInfo: null,
    pinUnlocked: false,
    adminPin: '',
    printersInfo: { defaultPrinter: '', printers: [] }
};

// ---------------- BAŞLATMA ----------------
document.addEventListener('DOMContentLoaded', async () => {
    initTheme();
    initNavigation();
    initFilters();
    updateSoundButton();

    const params = new URLSearchParams(window.location.search);
    const paramMasa = params.get('masa');
    const paramMusteri = params.get('musteri');
    const paramEkran = params.get('ekran');

    await refreshAll(true);

    if (paramMusteri === '1' && paramMasa) {
        enterCustomerMode(paramMasa);
    } else if (paramEkran === 'mutfak') {
        switchView('kitchen');
    } else if (paramMasa) {
        openTableOrder(paramMasa);
    }

    connectLiveEvents();
    setInterval(updateKitchenElapsedTick, 30000);
});

async function api(url, options = {}) {
    const extraHeaders = state.adminPin ? { 'X-Admin-Pin': state.adminPin } : {};
    const res = await fetch(url, {
        headers: { 'Content-Type': 'application/json', ...extraHeaders, ...(options.headers || {}) },
        ...options
    });
    if (!res.ok) {
        let errText = 'İşlem başarısız oldu';
        try {
            const j = await res.json();
            if (j && j.error) errText = j.error;
        } catch { }
        throw new Error(errText);
    }
    return res.json();
}

async function refreshAll(initial = false) {
    try {
        const data = await api('/api/bootstrap');
        state.settings = data.settings || {};
        state.tables = data.tables || [];
        state.menu = data.menu || [];
        state.openOrders = data.openOrders || [];
        state.kitchenOrders = data.kitchenOrders || [];

        if (initial) {
            state.draftDiscountType = state.settings.self_service_discount_type || 'percent';
            state.draftDiscountValue = parseFloat(state.settings.self_service_discount_value || '10') || 0;
        } else {
            const active = getActiveOrder();
            if (active) {
                state.draftSelfService = active.isSelfService;
                state.draftDiscountType = active.discountType || 'percent';
                state.draftDiscountValue = active.discountValue;
            }
        }

        renderHeaderAndBadges();
        renderWaiterCallBanner();
        renderTables();
        renderOrderView();
        renderKitchen();

        if (state.view === 'settings') {
            await loadSettingsTabDetails();
        }
    } catch (err) {
        toast('Sunucuya bağlanılamadı: ' + err.message, 'warn');
    }
}

// ---------------- ANLIK YAYIN (SSE) ----------------
function connectLiveEvents() {
    const pill = document.getElementById('live-pill');
    const es = new EventSource('/api/events');

    es.onopen = () => {
        pill.className = 'live-pill online';
        pill.textContent = '● Canlı';
    };

    es.onerror = () => {
        pill.className = 'live-pill offline';
        pill.textContent = '○ Bağlanıyor...';
    };

    es.onmessage = async (ev) => {
        try {
            const msg = JSON.parse(ev.data);
            if (!msg || msg.type === 'connected') return;

            if (msg.type === 'order_sent') {
                if (state.soundEnabled && state.view === 'kitchen') {
                    playBeep('new');
                }
                if (!state.isCustomerMode && state.view !== 'order' && msg.data?.tableName) {
                    toast(`🍳 Yeni sipariş: ${msg.data.tableName}`, 'success');
                }
            } else if (msg.type === 'kitchen_status' && msg.data?.status === 'ready') {
                if (!state.isCustomerMode) {
                    toast(`✅ Sipariş hazır: ${msg.data.tableName}`, 'success');
                    if (state.soundEnabled) playBeep('ready');
                }
            } else if (msg.type === 'waiter_call' && msg.data?.active && !state.isCustomerMode) {
                toast(`🔔 ${msg.data.tableName} garson çağırıyor!`, 'warn');
                if (state.soundEnabled) playBeep('warn');
            }

            await refreshAll(false);
        } catch { }
    };
}

// ---------------- TEMA & NAVİGASYON ----------------
function initTheme() {
    const saved = localStorage.getItem('kolaypos_theme') || 'light';
    document.documentElement.setAttribute('data-theme', saved);
    document.getElementById('btn-theme').textContent = saved === 'dark' ? '☀️' : '🌙';
}

function toggleTheme() {
    const cur = document.documentElement.getAttribute('data-theme') || 'light';
    const next = cur === 'dark' ? 'light' : 'dark';
    document.documentElement.setAttribute('data-theme', next);
    localStorage.setItem('kolaypos_theme', next);
    document.getElementById('btn-theme').textContent = next === 'dark' ? '☀️' : '🌙';
}

function initNavigation() {
    document.querySelectorAll('.nav-tab, .bnav-btn').forEach(btn => {
        btn.addEventListener('click', () => {
            const target = btn.getAttribute('data-view');
            if (target === 'order' && !state.selectedTable && !state.isQuickSale) {
                startQuickSale();
                return;
            }
            switchView(target);
        });
    });
}

function switchView(viewName) {
    if (viewName === 'settings') {
        const pin = (state.settings.admin_pin || '').trim();
        if (pin && !state.pinUnlocked) {
            const entered = window.prompt('Ayarlar PIN kodunu girin:');
            if (entered !== pin) {
                if (entered !== null) toast('Hatalı PIN kodu', 'warn');
                return;
            }
            state.pinUnlocked = true;
            state.adminPin = entered;
        }
    }

    state.view = viewName;
    toggleMobileCart(false);

    document.querySelectorAll('.view').forEach(v => v.classList.remove('active'));
    document.getElementById(`view-${viewName}`)?.classList.add('active');

    document.querySelectorAll('.nav-tab, .bnav-btn').forEach(b => {
        b.classList.toggle('active', b.getAttribute('data-view') === viewName);
    });

    if (viewName === 'settings') {
        loadSettingsTabDetails();
    } else if (viewName === 'kitchen') {
        renderKitchen();
    } else if (viewName === 'tables') {
        renderTables();
    }
}

function enterCustomerMode(tableName) {
    state.isCustomerMode = true;
    state.selectedTable = tableName;
    state.isQuickSale = false;

    document.getElementById('desktop-nav').classList.add('hidden');
    document.getElementById('bottom-nav').classList.add('hidden');
    document.getElementById('btn-connect-qr').classList.add('hidden');
    document.getElementById('btn-back-tables').classList.add('hidden');
    document.getElementById('cashier-actions-row').classList.add('hidden');
    document.getElementById('btn-call-waiter-customer').classList.remove('hidden');
    document.getElementById('mobile-cart-bar').classList.add('customer-bottom');
    document.getElementById('header-subtitle').textContent = `${tableName} • Müşteri Menü`;

    switchView('order');
    renderOrderView();
}

function initFilters() {
    document.querySelectorAll('#table-filter-group .chip').forEach(ch => {
        ch.addEventListener('click', () => {
            document.querySelectorAll('#table-filter-group .chip').forEach(c => c.classList.remove('active'));
            ch.classList.add('active');
            state.tableFilter = ch.getAttribute('data-tfilter');
            renderTables();
        });
    });

    document.querySelectorAll('#kitchen-station-group .chip').forEach(ch => {
        ch.addEventListener('click', () => {
            document.querySelectorAll('#kitchen-station-group .chip').forEach(c => c.classList.remove('active'));
            ch.classList.add('active');
            state.kitchenStation = ch.getAttribute('data-station');
            renderKitchen();
        });
    });
}

// ---------------- ÜST BAR & ROZETLER ----------------
function renderHeaderAndBadges() {
    const bname = state.settings.business_name || 'KolayPOS';
    document.getElementById('brand-name').textContent = bname;

    const occupiedCount = state.tables.filter(t => t.isOccupied).length;
    const kitchenCount = state.kitchenOrders.length;

    updateBadge('badge-tables-desk', occupiedCount);
    updateBadge('badge-tables-mob', occupiedCount);
    updateBadge('badge-kitchen-desk', kitchenCount);
    updateBadge('badge-kitchen-mob', kitchenCount);
}

function updateBadge(id, count) {
    const el = document.getElementById(id);
    if (!el) return;
    el.textContent = count;
    el.classList.toggle('hidden', count <= 0);
}

function renderWaiterCallBanner() {
    const banner = document.getElementById('waiter-call-banner');
    if (state.isCustomerMode) {
        banner.classList.add('hidden');
        return;
    }

    const callers = state.tables.filter(t => t.waiterCall);
    if (callers.length === 0) {
        banner.classList.add('hidden');
        return;
    }

    banner.classList.remove('hidden');
    banner.innerHTML = callers.map(t => `
        <div style="display:flex;align-items:center;gap:10px;width:100%;justify-content:space-between;">
            <span>🔔 <strong>${escapeHtml(t.Name || t.name)}</strong> garson çağırıyor!</span>
            <button class="btn btn-soft btn-sm" onclick="dismissWaiterCall('${escapeJs(t.Name || t.name)}')">Tamam / Görüldü</button>
        </div>
    `).join('');
}

async function dismissWaiterCall(tableName) {
    await api(`/api/tables/${encodeURIComponent(tableName)}/waiter-call`, {
        method: 'POST',
        body: JSON.stringify({ active: false })
    });
    await refreshAll(false);
}

async function callWaiterFromCustomer() {
    if (!state.selectedTable) return;
    await api(`/api/tables/${encodeURIComponent(state.selectedTable)}/waiter-call`, {
        method: 'POST',
        body: JSON.stringify({ active: true })
    });
    toast('🔔 Garson çağrınız iletildi!', 'success');
}

// ---------------- 1. MASALAR ----------------
function renderTables() {
    const grid = document.getElementById('tables-grid');
    const stats = document.getElementById('tables-stats-text');
    const occupied = state.tables.filter(t => t.isOccupied).length;
    const empty = state.tables.length - occupied;
    stats.textContent = `${occupied} Dolu • ${empty} Boş`;

    let filtered = state.tables;
    if (state.tableFilter === 'occupied') filtered = filtered.filter(t => t.isOccupied);
    if (state.tableFilter === 'empty') filtered = filtered.filter(t => !t.isOccupied);

    if (filtered.length === 0) {
        grid.innerHTML = `<div class="empty-state" style="grid-column:1/-1;"><p>Bu filtrede masa bulunamadı.</p></div>`;
        return;
    }

    grid.innerHTML = filtered.map(t => {
        const cls = t.isOccupied ? (t.kitchenReady ? 'table-card kitchen-ready' : 'table-card occupied') : 'table-card';
        const stateText = t.isOccupied
            ? (t.waiterCall ? '🔔 Çağrı' : (t.kitchenReady ? '✅ Hazır' : '🔥 Dolu'))
            : 'Boş';

        return `
            <div class="${cls}" onclick="openTableOrder('${escapeJs(t.name)}')">
                <div class="table-top">
                    <span class="table-name">${escapeHtml(t.name)}</span>
                    <span class="table-state">${stateText}</span>
                </div>
                <div class="table-bottom">
                    ${t.isOccupied
                        ? `<div class="table-total">${formatMoney(t.activeTotal)}</div>
                           <div class="table-sub">${t.activeItemCount} ürün</div>`
                        : `<div class="table-sub">Sipariş için dokun</div>`}
                </div>
            </div>
        `;
    }).join('');
}

function openTableOrder(tableName) {
    state.selectedTable = tableName;
    state.isQuickSale = false;
    state.draftItems = [];

    const existing = getActiveOrder();
    if (existing) {
        state.draftSelfService = existing.isSelfService;
        state.draftDiscountType = existing.discountType || 'percent';
        state.draftDiscountValue = existing.discountValue;
    } else {
        state.draftSelfService = false;
        state.draftDiscountType = state.settings.self_service_discount_type || 'percent';
        state.draftDiscountValue = parseFloat(state.settings.self_service_discount_value || '10') || 0;
    }

    switchView('order');
    renderOrderView();
}

function startQuickSale() {
    state.selectedTable = null;
    state.isQuickSale = true;
    state.quickSaleOrderId = null;
    state.draftItems = [];
    state.draftSelfService = false;
    state.draftDiscountType = state.settings.self_service_discount_type || 'percent';
    state.draftDiscountValue = parseFloat(state.settings.self_service_discount_value || '10') || 0;

    switchView('order');
    renderOrderView();
}

function getActiveOrder() {
    if (state.isQuickSale) {
        return state.quickSaleOrderId ? (state.openOrders.find(o => o.id === state.quickSaleOrderId) || null) : null;
    }
    if (!state.selectedTable) return null;
    return state.openOrders.find(o => !o.isQuickSale && o.tableName === state.selectedTable) || null;
}

// ---------------- 2. SİPARİŞ & MENÜ & SEPET ----------------
function renderOrderView() {
    const label = state.isQuickSale ? '⚡ Hızlı Satış (Gel-Al)' : (state.selectedTable || 'Masa Seçin');
    document.getElementById('active-target-label').textContent = label;
    document.getElementById('cart-title').textContent = label;

    renderCategories();
    renderMenuItems();
    renderCart();
}

function renderCategories() {
    const bar = document.getElementById('category-bar');
    const cats = ['Tümü', ...new Set(state.menu.map(m => m.category))];
    if (!cats.includes(state.selectedCategory)) state.selectedCategory = 'Tümü';

    bar.innerHTML = cats.map(c => `
        <button class="cat-pill ${c === state.selectedCategory ? 'active' : ''}" onclick="selectCategory('${escapeJs(c)}')">
            ${escapeHtml(c)}
        </button>
    `).join('');
}

function selectCategory(cat) {
    state.selectedCategory = cat;
    renderCategories();
    renderMenuItems();
}

function renderMenuItems() {
    const grid = document.getElementById('menu-grid');
    const search = (document.getElementById('menu-search')?.value || '').trim().toLocaleLowerCase('tr');

    const items = state.menu.filter(m => {
        const catOk = state.selectedCategory === 'Tümü' || m.category === state.selectedCategory;
        const searchOk = !search || m.name.toLocaleLowerCase('tr').includes(search) || m.category.toLocaleLowerCase('tr').includes(search);
        return catOk && searchOk;
    });

    if (items.length === 0) {
        grid.innerHTML = `<div class="empty-state" style="grid-column:1/-1;"><p>Aranan ürün bulunamadı.</p></div>`;
        return;
    }

    grid.innerHTML = items.map(m => {
        const inDraft = state.draftItems.filter(d => d.menuItemId === m.id).reduce((s, d) => s + d.quantity, 0);
        return `
            <button class="menu-card ${inDraft > 0 ? 'in-cart' : ''}" onclick="addToDraft(${m.id})">
                ${inDraft > 0 ? `<span class="menu-qty-badge">+${inDraft}</span>` : ''}
                <div>
                    <div class="menu-cat-lbl">${escapeHtml(m.category)}</div>
                    <div class="menu-name">${escapeHtml(m.name)}</div>
                </div>
                <div class="menu-price">${formatMoney(m.price)}</div>
            </button>
        `;
    }).join('');
}

function addToDraft(menuId) {
    const item = state.menu.find(m => m.id === menuId);
    if (!item) return;

    const existing = state.draftItems.find(d => d.menuItemId === menuId && !d.note);
    if (existing) {
        existing.quantity += 1;
    } else {
        state.draftItems.push({
            menuItemId: item.id,
            name: item.name,
            category: item.category,
            station: item.station || 'Mutfak',
            unitPrice: item.price,
            quantity: 1,
            note: ''
        });
    }

    renderMenuItems();
    renderCart();
}

function adjustDraftQty(index, delta) {
    const item = state.draftItems[index];
    if (!item) return;
    item.quantity += delta;
    if (item.quantity <= 0) {
        state.draftItems.splice(index, 1);
    }
    renderMenuItems();
    renderCart();
}

function clearDraft() {
    state.draftItems = [];
    renderMenuItems();
    renderCart();
}

async function adjustSavedItem(orderId, itemId, delta) {
    if (state.isCustomerMode) return;
    await api(`/api/orders/${orderId}/items/${itemId}/adjust`, {
        method: 'POST',
        body: JSON.stringify({ delta })
    });
    await refreshAll(false);
}

function openNoteModal(index) {
    state.editingNoteIndex = index;
    const item = state.draftItems[index];
    if (!item) return;
    document.getElementById('note-modal-title').textContent = `Not: ${item.name}`;
    document.getElementById('txt-item-note').value = item.note || '';
    document.getElementById('note-modal').classList.remove('hidden');
}

function closeNoteModal() {
    document.getElementById('note-modal').classList.add('hidden');
}

function appendQuickNote(text) {
    const inp = document.getElementById('txt-item-note');
    const cur = inp.value.trim();
    if (!cur) inp.value = text;
    else if (!cur.includes(text)) inp.value = `${cur}, ${text}`;
}

function saveItemNote() {
    if (state.editingNoteIndex === null) return;
    const item = state.draftItems[state.editingNoteIndex];
    if (item) {
        item.note = document.getElementById('txt-item-note').value.trim();
    }
    closeNoteModal();
    renderCart();
}

async function onSelfServiceToggle() {
    state.draftSelfService = document.getElementById('chk-self-service').checked;
    const existing = getActiveOrder();
    if (existing) {
        await api(`/api/orders/${existing.id}/self-service`, {
            method: 'POST',
            body: JSON.stringify({
                isSelfService: state.draftSelfService,
                discountType: state.draftDiscountType,
                discountValue: state.draftDiscountValue
            })
        });
        await refreshAll(false);
    } else {
        renderCart();
    }
}

async function onSelfServiceParamsChange() {
    state.draftDiscountType = document.getElementById('ss-type').value;
    state.draftDiscountValue = Math.max(0, parseFloat(document.getElementById('ss-value').value) || 0);
    const existing = getActiveOrder();
    if (existing && state.draftSelfService) {
        await api(`/api/orders/${existing.id}/self-service`, {
            method: 'POST',
            body: JSON.stringify({
                isSelfService: true,
                discountType: state.draftDiscountType,
                discountValue: state.draftDiscountValue
            })
        });
        await refreshAll(false);
    } else {
        renderCart();
    }
}

function computePreviewTotals() {
    const existing = getActiveOrder();
    const existingItems = existing ? existing.items : [];
    const allItems = [...existingItems, ...state.draftItems];

    const subtotal = round2(allItems.reduce((s, i) => s + (i.unitPrice * i.quantity), 0));
    const totalQty = allItems.reduce((s, i) => s + i.quantity, 0);

    let discountAmount = 0;
    if (state.draftSelfService && state.draftDiscountValue > 0 && subtotal > 0) {
        discountAmount = state.draftDiscountType === 'fixed'
            ? Math.min(subtotal, round2(state.draftDiscountValue))
            : round2(subtotal * (state.draftDiscountValue / 100));
    }

    const afterDiscount = Math.max(0, subtotal - discountAmount);
    const taxType = existing ? existing.taxType : (state.settings.tax_type || 'percent');
    const taxRate = existing ? existing.taxRate : (parseFloat(state.settings.tax_rate || '10') || 0);
    const taxIncluded = existing ? existing.taxIncluded : ((state.settings.tax_included || '1') === '1');

    let taxAmount = 0;
    if (afterDiscount > 0 && taxRate > 0) {
        if (taxType === 'fixed') {
            taxAmount = round2(taxRate);
        } else {
            taxAmount = taxIncluded
                ? round2(afterDiscount - (afterDiscount / (1 + taxRate / 100)))
                : round2(afterDiscount * (taxRate / 100));
        }
    }

    const grandTotal = taxIncluded ? afterDiscount : (afterDiscount + taxAmount);

    return {
        subtotal,
        discountAmount,
        taxAmount,
        taxType,
        taxRate,
        taxIncluded,
        grandTotal,
        totalQty
    };
}

function renderCart() {
    const existing = getActiveOrder();
    const draftSection = document.getElementById('draft-section');
    const existingSection = document.getElementById('existing-section');
    const emptyState = document.getElementById('cart-empty-state');

    const hasDraft = state.draftItems.length > 0;
    const hasExisting = existing && existing.items && existing.items.length > 0;

    draftSection.classList.toggle('hidden', !hasDraft);
    existingSection.classList.toggle('hidden', !hasExisting);
    emptyState.classList.toggle('hidden', hasDraft || hasExisting);

    if (hasDraft) {
        document.getElementById('draft-items-list').innerHTML = state.draftItems.map((it, idx) => `
            <div class="cart-item draft">
                <div class="ci-info">
                    <div class="ci-name">${escapeHtml(it.name)}</div>
                    <div class="ci-meta">
                        <span>${formatMoney(it.unitPrice * it.quantity)}</span>
                        ${it.note ? `<span class="ci-note">Not: ${escapeHtml(it.note)}</span>` : ''}
                    </div>
                </div>
                <div class="ci-actions">
                    <button class="qty-btn" title="Not Ekle" onclick="openNoteModal(${idx})">✏️</button>
                    <button class="qty-btn" onclick="adjustDraftQty(${idx}, -1)">−</button>
                    <span class="qty-val">${it.quantity}</span>
                    <button class="qty-btn" onclick="adjustDraftQty(${idx}, 1)">+</button>
                </div>
            </div>
        `).join('');
    }

    if (hasExisting) {
        const stText = existing.kitchenOverallStatus === 'ready' ? 'Hazır ✅' : (existing.kitchenOverallStatus === 'preparing' ? 'Hazırlanıyor 👨‍🍳' : 'Mutfakta ⏳');
        document.getElementById('existing-status-badge').textContent = stText;

        document.getElementById('existing-items-list').innerHTML = existing.items.map(it => `
            <div class="cart-item">
                <div class="ci-info">
                    <div class="ci-name">
                        ${escapeHtml(it.name)}
                        ${it.isNewAddition ? '<span class="badge-new">YENİ</span>' : ''}
                    </div>
                    <div class="ci-meta">
                        <span>${formatMoney(it.unitPrice * it.quantity)}</span>
                        ${it.note ? `<span class="ci-note">Not: ${escapeHtml(it.note)}</span>` : ''}
                    </div>
                </div>
                <div class="ci-actions">
                    ${state.isCustomerMode
                        ? `<span class="qty-val">${it.quantity}x</span>`
                        : `<button class="qty-btn" onclick="adjustSavedItem(${existing.id}, ${it.id}, -1)">−</button>
                           <span class="qty-val">${it.quantity}</span>
                           <button class="qty-btn" onclick="adjustSavedItem(${existing.id}, ${it.id}, 1)">+</button>`
                    }
                </div>
            </div>
        `).join('');
    }

    // Self service controls
    const chk = document.getElementById('chk-self-service');
    const ssCtrl = document.getElementById('self-service-controls');
    const ssType = document.getElementById('ss-type');
    const ssVal = document.getElementById('ss-value');
    chk.checked = state.draftSelfService;
    ssCtrl.classList.toggle('hidden', !state.draftSelfService);
    ssType.value = state.draftDiscountType;
    if (document.activeElement !== ssVal) {
        ssVal.value = state.draftDiscountValue;
    }

    // Totals
    const t = computePreviewTotals();
    document.getElementById('lbl-subtotal').textContent = formatMoney(t.subtotal);

    const rowDisc = document.getElementById('row-discount');
    rowDisc.classList.toggle('hidden', t.discountAmount <= 0);
    document.getElementById('lbl-discount').textContent = `-${formatMoney(t.discountAmount)}`;

    const taxLabel = t.taxType === 'fixed'
        ? `Vergi (${t.taxIncluded ? 'Dahil' : 'Eklenen'})`
        : `KDV (%${t.taxRate} ${t.taxIncluded ? 'Dahil' : 'Hariç'})`;
    document.getElementById('lbl-tax-name').textContent = taxLabel;
    document.getElementById('lbl-tax').textContent = formatMoney(t.taxAmount);
    document.getElementById('lbl-grand-total').textContent = formatMoney(t.grandTotal);

    // Send & Pay buttons
    const sendBtn = document.getElementById('btn-send-order');
    const draftQty = state.draftItems.reduce((s, i) => s + i.quantity, 0);
    sendBtn.disabled = !hasDraft;
    if (hasDraft && hasExisting) {
        sendBtn.textContent = `➕ Yeni Ürünleri Gönder (${draftQty})`;
    } else if (hasDraft) {
        sendBtn.textContent = `🚀 Siparişi Gönder (${draftQty})`;
    } else {
        sendBtn.textContent = '🚀 Siparişi Gönder';
    }

    const cashierRow = document.getElementById('cashier-actions-row');
    cashierRow.classList.toggle('hidden', state.isCustomerMode || !hasExisting);
    document.getElementById('btn-print-bill')?.classList.toggle('hidden', state.isCustomerMode || !(hasExisting || hasDraft));
    document.getElementById('btn-move-table')?.classList.toggle('hidden', state.isCustomerMode || !hasExisting);

    // Mobile sticky cart bar
    document.getElementById('mcb-count').textContent = t.totalQty;
    document.getElementById('mcb-total').textContent = formatMoney(t.grandTotal);
    document.getElementById('mcb-label').textContent = hasDraft ? `Gönderilmeyi Bekleyen: ${draftQty}` : (hasExisting ? 'Açık Adisyon / Ödeme' : 'Sepet Boş');
    document.getElementById('mcb-sub').textContent = hasDraft ? 'Mutfağa göndermek için dokun' : (hasExisting ? 'Ödeme almak için dokun' : 'Menüden ürün ekleyin');
}

function toggleMobileCart(open) {
    const panel = document.getElementById('cart-panel');
    const backdrop = document.getElementById('cart-backdrop');
    panel.classList.toggle('open', open);
    if (backdrop) backdrop.classList.toggle('hidden', !open);
}

async function sendOrder() {
    if (state.draftItems.length === 0) return;

    const existing = getActiveOrder();
    const sentItemsSnapshot = state.draftItems.map(i => ({ ...i }));
    try {
        const order = await api('/api/orders/send', {
            method: 'POST',
            body: JSON.stringify({
                orderId: existing ? existing.id : null,
                tableName: state.isQuickSale ? '' : state.selectedTable,
                isQuickSale: state.isQuickSale,
                isSelfService: state.draftSelfService,
                discountType: state.draftDiscountType,
                discountValue: state.draftDiscountValue,
                items: state.draftItems
            })
        });

        state.draftItems = [];
        toggleMobileCart(false);

        const printNote = order.printStatus ? ` • 🖨️ ${order.printStatus}` : '';
        if (state.isQuickSale && !state.isCustomerMode) {
            state.quickSaleOrderId = order.id;
            toast(`✅ Sipariş mutfağa iletildi (${order.tableName})${printNote}`, 'success');
            await refreshAll(false);
            if (isBrowserAutoPrintEnabled() && (state.settings.auto_print_on_send ?? '1') === '1') {
                printKitchenTicketHtml(order, sentItemsSnapshot);
            }
            openPayModalForOrder(order);
        } else {
            toast(`✅ Sipariş mutfağa iletildi!${printNote}`, 'success');
            await refreshAll(false);
            if (!state.isCustomerMode && isBrowserAutoPrintEnabled() && (state.settings.auto_print_on_send ?? '1') === '1') {
                printKitchenTicketHtml(order, sentItemsSnapshot);
            }
        }
    } catch (err) {
        toast(err.message, 'warn');
    }
}

// ---------------- ÖDEME ALMA ----------------
let _payingOrderId = null;

function openPayModal() {
    const existing = getActiveOrder();
    if (!existing) return;
    openPayModalForOrder(existing);
}

function openPayModalForOrder(order) {
    _payingOrderId = order.id;
    document.getElementById('pay-table-name').textContent = order.tableName;
    document.getElementById('pay-amount-big').textContent = formatMoney(order.grandTotal);
    const desc = order.isSelfService && order.discountAmount > 0
        ? `Ara Toplam: ${formatMoney(order.subtotal)} • Self Servis İndirimi: -${formatMoney(order.discountAmount)}`
        : `${order.itemVarietyCount} çeşit, ${order.totalQuantity} adet ürün`;
    document.getElementById('pay-breakdown').textContent = desc;
    document.getElementById('pay-modal').classList.remove('hidden');
}

function closePayModal() {
    document.getElementById('pay-modal').classList.add('hidden');
    _payingOrderId = null;
}

async function completePayment(method) {
    if (!_payingOrderId) return;
    try {
        const paidOrder = await api(`/api/orders/${_payingOrderId}/pay`, {
            method: 'POST',
            body: JSON.stringify({
                paymentMethod: method,
                isSelfService: state.draftSelfService,
                discountType: state.draftDiscountType,
                discountValue: state.draftDiscountValue
            })
        });
        closePayModal();
        toggleMobileCart(false);
        const printNote = paidOrder.printStatus ? ` • 🖨️ ${paidOrder.printStatus}` : '';
        toast(`💰 ${method} ile hesap kapatıldı!${printNote}`, 'success');
        state.draftItems = [];
        state.quickSaleOrderId = null;
        await refreshAll(false);
        if (!state.isCustomerMode && isBrowserAutoPrintEnabled() && (state.settings.auto_print_on_pay ?? '1') === '1') {
            printCustomerReceiptHtml(paidOrder);
        }
        if (!state.isCustomerMode && !state.isQuickSale) {
            switchView('tables');
        }
    } catch (err) {
        toast(err.message, 'warn');
    }
}

async function cancelActiveOrder() {
    const existing = getActiveOrder();
    if (!existing) return;
    if (!window.confirm(`${existing.tableName} siparişi tamamen iptal edilsin mi?`)) return;

    await api(`/api/orders/${existing.id}/cancel`, { method: 'POST' });
    state.draftItems = [];
    state.quickSaleOrderId = null;
    toggleMobileCart(false);
    toast('Sipariş iptal edildi.', 'warn');
    await refreshAll(false);
    switchView('tables');
}

// ---------------- MASA TAŞIMA & FİŞ YAZDIRMA ----------------
function openMoveModal() {
    const existing = getActiveOrder();
    if (!existing) return;
    const emptyTables = state.tables.filter(t => !t.isOccupied);
    const box = document.getElementById('move-tables-list');
    if (emptyTables.length === 0) {
        box.innerHTML = `<span class="muted-sm">Taşınabilecek boş masa bulunmuyor.</span>`;
    } else {
        box.innerHTML = emptyTables.map(t => `
            <button class="btn btn-soft" onclick="moveOrderTo('${escapeJs(t.name)}')">${escapeHtml(t.name)}</button>
        `).join('');
    }
    document.getElementById('move-modal').classList.remove('hidden');
}

function closeMoveModal() {
    document.getElementById('move-modal').classList.add('hidden');
}

async function moveOrderTo(targetTable) {
    const existing = getActiveOrder();
    if (!existing) return;
    try {
        await api(`/api/orders/${existing.id}/move`, {
            method: 'POST',
            body: JSON.stringify({ targetTable })
        });
        closeMoveModal();
        state.selectedTable = targetTable;
        state.isQuickSale = false;
        state.quickSaleOrderId = null;
        toast(`🔄 Sipariş "${targetTable}" masasına taşındı.`, 'success');
        await refreshAll(false);
        renderOrderView();
    } catch (err) {
        toast(err.message, 'warn');
    }
}

function isBrowserAutoPrintEnabled() {
    const mode = (state.settings.auto_print_mode || 'windows').toLowerCase();
    return mode === 'browser' || mode === 'both';
}

function isWindowsAutoPrintEnabled() {
    const mode = (state.settings.auto_print_mode || 'windows').toLowerCase();
    return mode === 'windows' || mode === 'both';
}

function renderReceiptHtmlAndPrint(html) {
    const el = document.getElementById('print-receipt');
    const paper = state.settings.printer_paper_width || '80mm';
    el.className = paper === '58mm' ? 'print-receipt paper-58' : 'print-receipt';
    el.innerHTML = html;
    window.print();
}

function printCustomerReceiptHtml(order) {
    const bname = state.settings.business_name || 'KolayPOS';
    const dtStr = new Date(order.closedAt || order.updatedAt || Date.now()).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' });
    const rowsHtml = (order.items || []).map(it => `
        <div class="pr-row">
            <span>${it.quantity}x ${escapeHtml(it.name)}</span>
            <span>${formatMoney(it.unitPrice * it.quantity)}</span>
        </div>
        ${it.note ? `<div style="font-size:10px;padding-left:10px;">Not: ${escapeHtml(it.note)}</div>` : ''}
    `).join('');

    renderReceiptHtmlAndPrint(`
        <div class="pr-center pr-big">${escapeHtml(bname)}</div>
        <div class="pr-center">${escapeHtml(order.tableName)} • Fiş #${order.id}</div>
        <div class="pr-center">${dtStr}</div>
        <div class="pr-line"></div>
        ${rowsHtml}
        <div class="pr-line"></div>
        <div class="pr-row"><span>Ara Toplam</span><span>${formatMoney(order.subtotal)}</span></div>
        ${order.discountAmount > 0 ? `<div class="pr-row"><span>Self Servis İnd.</span><span>-${formatMoney(order.discountAmount)}</span></div>` : ''}
        <div class="pr-row"><span>${order.taxType === 'fixed' ? 'Vergi' : 'KDV (%' + order.taxRate + ')'}</span><span>${formatMoney(order.taxAmount)}</span></div>
        <div class="pr-line"></div>
        <div class="pr-row pr-big"><span>TOPLAM</span><span>${formatMoney(order.grandTotal)}</span></div>
        ${order.paymentMethod ? `<div class="pr-row pr-bold"><span>Ödeme</span><span>${escapeHtml(order.paymentMethod)}</span></div>` : ''}
        <div class="pr-line"></div>
        <div class="pr-center" style="margin-top:8px;">Afiyet Olsun!</div>
    `);
}

function printKitchenTicketHtml(order, sentItems) {
    if (!sentItems || sentItems.length === 0) return;
    const nowStr = new Date().toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit', second: '2-digit' });
    const rowsHtml = sentItems.map(it => `
        <div class="pr-bold" style="margin-top:4px;">${it.quantity}x ${escapeHtml(it.name)}</div>
        <div style="font-size:10px;">[${escapeHtml(it.station || 'Mutfak')}]</div>
        ${it.note ? `<div class="pr-bold" style="font-size:11px;padding-left:8px;">&gt;&gt; NOT: ${escapeHtml(it.note)}</div>` : ''}
    `).join('');

    renderReceiptHtmlAndPrint(`
        <div class="pr-center pr-bold">MUTFAK SİPARİŞ FİŞİ</div>
        <div class="pr-center pr-big">${escapeHtml(order.tableName)}</div>
        <div class="pr-center">Sipariş #${order.id} • ${nowStr}</div>
        <div class="pr-line"></div>
        ${rowsHtml}
        <div class="pr-line"></div>
    `);
}

async function printReceipt() {
    const existing = getActiveOrder();
    const items = [...(existing ? existing.items : []), ...state.draftItems];
    if (items.length === 0) {
        toast('Yazdırılacak ürün yok', 'warn');
        return;
    }

    if (isWindowsAutoPrintEnabled() && existing && state.draftItems.length === 0) {
        try {
            const res = await api(`/api/orders/${existing.id}/print`, { method: 'POST', body: '{}' });
            toast(res.ok ? `🖨️ ${res.message}` : `⚠️ ${res.message}`, res.ok ? 'success' : 'warn');
            return;
        } catch (err) {
            toast(err.message, 'warn');
        }
    }

    const totals = computePreviewTotals();
    const bname = state.settings.business_name || 'KolayPOS';
    const tableLbl = existing ? existing.tableName : (state.isQuickSale ? 'Hızlı Satış' : (state.selectedTable || 'Adisyon'));
    const nowStr = new Date().toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' });

    const rowsHtml = items.map(it => `
        <div class="pr-row">
            <span>${it.quantity}x ${escapeHtml(it.name)}</span>
            <span>${formatMoney(it.unitPrice * it.quantity)}</span>
        </div>
        ${it.note ? `<div style="font-size:10px;padding-left:10px;">Not: ${escapeHtml(it.note)}</div>` : ''}
    `).join('');

    renderReceiptHtmlAndPrint(`
        <div class="pr-center pr-big">${escapeHtml(bname)}</div>
        <div class="pr-center">${escapeHtml(tableLbl)}</div>
        <div class="pr-center">${nowStr}</div>
        <div class="pr-line"></div>
        ${rowsHtml}
        <div class="pr-line"></div>
        <div class="pr-row"><span>Ara Toplam</span><span>${formatMoney(totals.subtotal)}</span></div>
        ${totals.discountAmount > 0 ? `<div class="pr-row"><span>Self Servis İnd.</span><span>-${formatMoney(totals.discountAmount)}</span></div>` : ''}
        <div class="pr-row"><span>${totals.taxType === 'fixed' ? 'Vergi' : 'KDV (%' + totals.taxRate + ')'}</span><span>${formatMoney(totals.taxAmount)}</span></div>
        <div class="pr-line"></div>
        <div class="pr-row pr-big"><span>TOPLAM</span><span>${formatMoney(totals.grandTotal)}</span></div>
        <div class="pr-line"></div>
        <div class="pr-center" style="margin-top:8px;">Afiyet Olsun!</div>
    `);
}

// ---------------- 3. MUTFAK EKRANI ----------------
function renderKitchen() {
    const grid = document.getElementById('kitchen-grid');
    const empty = document.getElementById('kitchen-empty');

    const station = state.kitchenStation;
    const filtered = state.kitchenOrders
        .map(order => {
            const visibleItems = station === 'Tümü'
                ? order.items
                : order.items.filter(i => i.station === station);
            return { ...order, visibleItems };
        })
        .filter(o => o.visibleItems.some(i => i.kitchenStatus !== 'ready'));

    if (filtered.length === 0) {
        grid.innerHTML = '';
        empty.classList.remove('hidden');
        return;
    }

    empty.classList.add('hidden');
    grid.innerHTML = filtered.map(o => {
        const activeItems = o.visibleItems.filter(i => i.kitchenStatus !== 'ready');
        const varietyCount = activeItems.length;
        const totalQty = activeItems.reduce((s, i) => s + i.quantity, 0);
        const createdTime = formatTime(o.createdAt);
        const elapsedText = calcElapsedText(o.createdAt);
        const isPrep = o.kitchenOverallStatus === 'preparing';

        return `
            <div class="k-card status-${isPrep ? 'preparing' : 'pending'}">
                <div class="k-head">
                    <div class="k-head-row">
                        <span class="k-table">${escapeHtml(o.tableName)}</span>
                        <span class="k-elapsed" data-created="${escapeHtml(o.createdAt)}">⏱ ${elapsedText}</span>
                    </div>
                    <div class="k-meta">
                        <span>Saat: ${createdTime} • ${varietyCount} çeşit (${totalQty} adet)</span>
                        <span>${formatMoney(o.grandTotal)}</span>
                    </div>
                </div>

                <div class="k-items">
                    ${o.visibleItems.map(it => `
                        <div class="k-item ${it.kitchenStatus === 'ready' ? 'is-ready' : ''}">
                            <div>
                                <div class="k-item-name">${it.quantity}x ${escapeHtml(it.name)}</div>
                                ${it.note ? `<div class="k-item-note">Not: ${escapeHtml(it.note)}</div>` : ''}
                            </div>
                            ${it.isNewAddition
                                ? `<span class="badge-new">YENİ EKLENDİ</span>`
                                : (it.kitchenStatus === 'ready' ? `<span class="muted-sm">✓ Verildi</span>` : '')}
                        </div>
                    `).join('')}
                </div>

                <div class="k-foot">
                    ${isPrep
                        ? `<button class="btn btn-success btn-block" onclick="setKitchenStatus(${o.id}, 'ready')">✅ Hazır / Tamamlandı</button>`
                        : `<button class="btn btn-amber btn-block" onclick="setKitchenStatus(${o.id}, 'preparing')">👨‍🍳 Hazırlanıyor</button>`
                    }
                    ${!isPrep
                        ? `<button class="btn btn-soft" title="Tek tıkla hazır" onclick="setKitchenStatus(${o.id}, 'ready')">✅</button>`
                        : ''
                    }
                </div>
            </div>
        `;
    }).join('');
}

async function setKitchenStatus(orderId, status) {
    await api(`/api/orders/${orderId}/kitchen-status`, {
        method: 'POST',
        body: JSON.stringify({ status, station: state.kitchenStation })
    });
    await refreshAll(false);
}

function updateKitchenElapsedTick() {
    document.querySelectorAll('.k-elapsed[data-created]').forEach(el => {
        el.textContent = '⏱ ' + calcElapsedText(el.getAttribute('data-created'));
    });
}

function toggleSound() {
    state.soundEnabled = !state.soundEnabled;
    localStorage.setItem('kolaypos_sound', state.soundEnabled ? '1' : '0');
    updateSoundButton();
    if (state.soundEnabled) playBeep('ready');
}

function updateSoundButton() {
    const btn = document.getElementById('btn-sound-toggle');
    if (btn) btn.textContent = state.soundEnabled ? '🔔 Ses Açık' : '🔕 Sessiz';
}

// ---------------- 4. AYARLAR & ÖZET ----------------
async function loadSettingsTabDetails() {
    await Promise.all([loadSummary(), loadNetworkInfo(), loadFullMenuForManage(), loadPrintersList(), loadServerPanel()]);
    populateSettingsInputs();
    renderTablesManageChips();
}

async function loadPrintersList() {
    try {
        const info = await api('/api/printers');
        state.printersInfo = info || { defaultPrinter: '', printers: [] };
        const printers = state.printersInfo.printers || [];
        const defName = state.printersInfo.defaultPrinter ? ` — ${state.printersInfo.defaultPrinter}` : '';

        const fillSelect = (id, defaultLabel, savedVal) => {
            const sel = document.getElementById(id);
            if (!sel) return;
            const opts = [`<option value="">${escapeHtml(defaultLabel)}${id === 'set-printer-name' ? escapeHtml(defName) : ''}</option>`];
            for (const p of printers) {
                opts.push(`<option value="${escapeHtml(p)}">${escapeHtml(p)}</option>`);
            }
            if (savedVal && !printers.includes(savedVal)) {
                opts.push(`<option value="${escapeHtml(savedVal)}">${escapeHtml(savedVal)} (Çevrimdışı)</option>`);
            }
            sel.innerHTML = opts.join('');
            sel.value = savedVal || '';
        };

        fillSelect('set-printer-name', '(Varsayılan Windows Yazıcısı)', state.settings.printer_name || '');
        fillSelect('set-kitchen-printer', '(Kasa Yazıcısı ile Aynı)', state.settings.kitchen_printer_name || '');
    } catch { }
}

async function loadSummary() {
    const s = await api('/api/summary');
    document.getElementById('summary-stats').innerHTML = `
        <div class="kpi-box"><div class="kpi-lbl">Bugünkü Toplam Ciro</div><div class="kpi-val">${formatMoney(s.totalRevenue)}</div></div>
        <div class="kpi-box"><div class="kpi-lbl">Tamamlanan / Açık</div><div class="kpi-val">${s.paidOrderCount} / ${s.openOrderCount}</div></div>
        <div class="kpi-box"><div class="kpi-lbl">💵 Nakit</div><div class="kpi-val">${formatMoney(s.cashRevenue)}</div></div>
        <div class="kpi-box"><div class="kpi-lbl">💳 Kredi Kartı</div><div class="kpi-val">${formatMoney(s.cardRevenue)}</div></div>
    `;

    const rec = document.getElementById('recent-paid-list');
    if (!s.recentPaidOrders || s.recentPaidOrders.length === 0) {
        rec.innerHTML = `<div class="muted-sm">Bugün henüz tamamlanmış ödeme yok.</div>`;
    } else {
        rec.innerHTML = s.recentPaidOrders.map(o => `
            <div class="recent-row">
                <span><strong>${escapeHtml(o.tableName)}</strong> • ${escapeHtml(o.paymentMethod)}</span>
                <span><strong>${formatMoney(o.grandTotal)}</strong> (${formatTime(o.closedAt || o.updatedAt)})</span>
            </div>
        `).join('');
    }
}

async function loadNetworkInfo() {
    state.networkInfo = await api('/api/network-info');
    if (!state.selectedLanUrl) {
        state.selectedLanUrl = state.networkInfo.primaryUrl;
    }
    applySelectedLanUrl(state.selectedLanUrl);

    const sel = document.getElementById('sel-qr-table');
    sel.innerHTML = state.tables.map(t => `<option value="${escapeHtml(t.name)}">${escapeHtml(t.name)}</option>`).join('');
    updateCustomerQrPreview();
}

function applySelectedLanUrl(url) {
    state.selectedLanUrl = url;
    const txt = document.getElementById('txt-primary-url');
    if (txt) txt.value = url;
    const qrHolder = document.getElementById('main-qr-holder');
    if (qrHolder) qrHolder.innerHTML = KolayQR.renderSvg(url, 150);

    const mTxt = document.getElementById('modal-primary-url');
    if (mTxt) mTxt.value = url;
    const mQr = document.getElementById('modal-qr-holder');
    if (mQr) mQr.innerHTML = KolayQR.renderSvg(url, 190);

    renderLanIpPills('settings-ip-pills');
    renderLanIpPills('modal-ip-pills');
    updateCustomerQrPreview();
}

function renderLanIpPills(containerId) {
    const el = document.getElementById(containerId);
    if (!el || !state.networkInfo || !state.networkInfo.urls) return;
    if (state.networkInfo.urls.length <= 1) {
        el.innerHTML = '';
        return;
    }
    el.innerHTML = state.networkInfo.urls.map(u => `
        <button class="chip ${u === state.selectedLanUrl ? 'active' : ''}" onclick="applySelectedLanUrl('${escapeJs(u)}')">
            ${escapeHtml(u.replace('http://', ''))}
        </button>
    `).join('');
}

function updateCustomerQrPreview() {
    if (!state.networkInfo) return;
    const base = state.selectedLanUrl || state.networkInfo.primaryUrl;
    const table = document.getElementById('sel-qr-table').value || 'Masa 1';
    const customerUrl = `${base}/?masa=${encodeURIComponent(table)}&musteri=1`;
    document.getElementById('lbl-customer-url').textContent = customerUrl;
}

function openCustomerQrLink() {
    const url = document.getElementById('lbl-customer-url').textContent;
    if (url) window.open(url, '_blank');
}

function openConnectModal() {
    api('/api/network-info').then(info => {
        state.networkInfo = info;
        if (!state.selectedLanUrl || !info.urls.includes(state.selectedLanUrl)) {
            state.selectedLanUrl = info.primaryUrl;
        }
        applySelectedLanUrl(state.selectedLanUrl);
        document.getElementById('connect-modal').classList.remove('hidden');
    });
}

function closeConnectModal() {
    document.getElementById('connect-modal').classList.add('hidden');
}

function copyPrimaryUrl() {
    const val = state.selectedLanUrl || (state.networkInfo && state.networkInfo.primaryUrl) || window.location.origin;
    navigator.clipboard?.writeText(val);
    toast('Adres kopyalandı: ' + val, 'success');
}

function populateSettingsInputs() {
    document.getElementById('set-business-name').value = state.settings.business_name || '';
    document.getElementById('set-tax-type').value = state.settings.tax_type || 'percent';
    document.getElementById('set-tax-rate').value = state.settings.tax_rate || '10';
    document.getElementById('set-tax-included').value = state.settings.tax_included || '1';
    document.getElementById('set-ss-type').value = state.settings.self_service_discount_type || 'percent';
    document.getElementById('set-ss-val').value = state.settings.self_service_discount_value || '10';
    document.getElementById('set-admin-pin').value = state.settings.admin_pin || '';

    const modeEl = document.getElementById('set-print-mode');
    if (modeEl) modeEl.value = state.settings.auto_print_mode || 'windows';
    const paperEl = document.getElementById('set-paper-width');
    if (paperEl) paperEl.value = state.settings.printer_paper_width || '80mm';
    const onPayEl = document.getElementById('set-print-on-pay');
    if (onPayEl) onPayEl.checked = (state.settings.auto_print_on_pay ?? '1') === '1';
    const onSendEl = document.getElementById('set-print-on-send');
    if (onSendEl) onSendEl.checked = (state.settings.auto_print_on_send ?? '1') === '1';
    const prnEl = document.getElementById('set-printer-name');
    if (prnEl) prnEl.value = state.settings.printer_name || '';
    const kPrnEl = document.getElementById('set-kitchen-printer');
    if (kPrnEl) kPrnEl.value = state.settings.kitchen_printer_name || '';
}

async function savePrinterSettings() {
    const payload = {
        auto_print_mode: document.getElementById('set-print-mode').value,
        printer_paper_width: document.getElementById('set-paper-width').value,
        auto_print_on_pay: document.getElementById('set-print-on-pay').checked ? '1' : '0',
        auto_print_on_send: document.getElementById('set-print-on-send').checked ? '1' : '0',
        printer_name: document.getElementById('set-printer-name').value || '',
        kitchen_printer_name: document.getElementById('set-kitchen-printer').value || ''
    };
    await api('/api/settings', { method: 'POST', body: JSON.stringify(payload) });
    toast('✅ Yazıcı ayarları kaydedildi!', 'success');
    await refreshAll(false);
}

async function testPrinter() {
    const mode = document.getElementById('set-print-mode')?.value || 'windows';
    if (mode === 'browser') {
        renderReceiptHtmlAndPrint(`
            <div class="pr-center pr-big">${escapeHtml(state.settings.business_name || 'KolayPOS')}</div>
            <div class="pr-center">YAZICI TEST FİŞİ</div>
            <div class="pr-line"></div>
            <div class="pr-row"><span>1x Adana Kebap</span><span>340,00 ₺</span></div>
            <div class="pr-row"><span>2x Çay</span><span>50,00 ₺</span></div>
            <div class="pr-line"></div>
            <div class="pr-row pr-big"><span>TOPLAM</span><span>390,00 ₺</span></div>
        `);
        return;
    }

    try {
        const res = await api('/api/printers/test', {
            method: 'POST',
            body: JSON.stringify({
                printerName: document.getElementById('set-printer-name')?.value || '',
                paperWidth: document.getElementById('set-paper-width')?.value || '80mm'
            })
        });
        toast(res.ok ? `🖨️ ${res.message}` : `⚠️ ${res.message}`, res.ok ? 'success' : 'warn');
        await loadServerPanel();
    } catch (err) {
        toast(err.message, 'warn');
    }
}

async function saveSettings() {
    const payload = {
        business_name: document.getElementById('set-business-name').value.trim() || 'KolayPOS',
        tax_type: document.getElementById('set-tax-type').value,
        tax_rate: document.getElementById('set-tax-rate').value || '0',
        tax_included: document.getElementById('set-tax-included').value,
        self_service_discount_type: document.getElementById('set-ss-type').value,
        self_service_discount_value: document.getElementById('set-ss-val').value || '0',
        admin_pin: document.getElementById('set-admin-pin').value.trim()
    };

    await api('/api/settings', { method: 'POST', body: JSON.stringify(payload) });
    state.adminPin = payload.admin_pin;
    state.pinUnlocked = true;
    toast('✅ Ayarlar kaydedildi!', 'success');
    await refreshAll(true);
}

// ---------------- SUNUCU & MARIADB PANELİ ----------------
let _srvHasPassword = false;

async function loadServerPanel() {
    try {
        const s = await api('/api/server/status');
        _srvHasPassword = !!s.hasDbPassword;

        const badge = document.getElementById('srv-status-badge');
        if (badge) {
            badge.className = s.state === 'Running' ? 'live-pill online' : 'live-pill offline';
            badge.textContent = s.state === 'Running' ? '● Çalışıyor' : `● ${s.state}`;
        }

        const pills = document.getElementById('srv-summary-pills');
        if (pills) {
            const dbAddr = s.allowRemoteDb ? `${s.primaryUrl.replace('http://', '').split(':')[0]}:${s.dbPort}` : `127.0.0.1:${s.dbPort}`;
            pills.innerHTML = `
                <span class="stats-pill">🌐 Web: :${s.httpPort}</span>
                <span class="stats-pill">🗄️ MariaDB: ${escapeHtml(dbAddr)}</span>
                <span class="stats-pill">🛡️ ${escapeHtml(s.storageEngine || 'InnoDB')} • Flush=${s.flushLogAtTrxCommit ?? 1}</span>
                <span class="stats-pill">🧠 RAM: ${escapeHtml(s.bufferPoolSize || '128M')}</span>
                <span class="stats-pill">🔐 Şifre: ${s.hasDbPassword ? 'Ayarlı' : 'Şifresiz'}</span>
                <span class="stats-pill">💾 Yedekler: ${s.backupsCount}</span>
            `;
        }

        document.getElementById('srv-http-port').value = s.httpPort;
        document.getElementById('srv-db-port').value = s.dbPort;
        document.getElementById('srv-db-user').value = s.dbUser || 'root';
        document.getElementById('srv-buffer-pool').value = s.bufferPoolSize || '128M';
        document.getElementById('srv-db-password').value = '';
        document.getElementById('srv-clear-pw').checked = false;
        document.getElementById('srv-allow-remote').checked = !!s.allowRemoteDb;
        document.getElementById('srv-open-browser').checked = !!s.openBrowserOnStart;

        const pwState = document.getElementById('srv-pw-state');
        if (pwState) pwState.textContent = s.hasDbPassword ? '(Şu an şifreli)' : '(Şu an şifresiz)';

        const logBox = document.getElementById('srv-logs-box');
        if (logBox) {
            logBox.textContent = (s.logs || []).join('\n') || 'Henüz kayıt yok.';
            logBox.scrollTop = logBox.scrollHeight;
        }

        updateServerSecurityHint();
    } catch (err) {
        const logBox = document.getElementById('srv-logs-box');
        if (logBox) logBox.textContent = 'Sunucu bilgisi alınamadı: ' + err.message;
    }
}

function onServerClearPwChange() {
    const clear = document.getElementById('srv-clear-pw').checked;
    const inp = document.getElementById('srv-db-password');
    if (clear) {
        inp.value = '';
        inp.disabled = true;
    } else {
        inp.disabled = false;
    }
    updateServerSecurityHint();
}

function updateServerSecurityHint() {
    const allowRemote = document.getElementById('srv-allow-remote')?.checked;
    const clear = document.getElementById('srv-clear-pw')?.checked;
    const typed = document.getElementById('srv-db-password')?.value || '';
    const willBePasswordless = clear || (!typed && !_srvHasPassword);
    document.getElementById('srv-sec-warn')?.classList.toggle('hidden', !(allowRemote && willBePasswordless));
}

async function saveServerConfig() {
    const httpPort = parseInt(document.getElementById('srv-http-port').value, 10);
    const dbPort = parseInt(document.getElementById('srv-db-port').value, 10);
    const dbPassword = document.getElementById('srv-db-password').value;
    const clearDbPassword = document.getElementById('srv-clear-pw').checked;
    const allowRemoteDb = document.getElementById('srv-allow-remote').checked;
    const bufferPoolSize = document.getElementById('srv-buffer-pool').value || '128M';
    const openBrowserOnStart = document.getElementById('srv-open-browser').checked;

    if (!httpPort || httpPort < 80 || httpPort > 65535) {
        toast('Web portu 80-65535 arasında olmalıdır.', 'warn');
        return;
    }
    if (!dbPort || dbPort < 1024 || dbPort > 65535) {
        toast('MariaDB portu 1024-65535 arasında olmalıdır.', 'warn');
        return;
    }
    if (httpPort === dbPort) {
        toast('Web portu ve MariaDB portu aynı olamaz.', 'warn');
        return;
    }

    const btn = document.getElementById('btn-save-server');
    btn.disabled = true;
    try {
        const currentPort = parseInt(window.location.port || '80', 10);
        const res = await api('/api/server/config', {
            method: 'POST',
            body: JSON.stringify({
                httpPort,
                dbPort,
                dbPassword,
                clearDbPassword,
                allowRemoteDb,
                bufferPoolSize,
                openBrowserOnStart
            })
        });

        if (res.restarting) {
            toast('⏳ Ayarlar kaydedildi, sunucu yeniden başlatılıyor...', 'success');
            await waitForServerAndReconnect(httpPort, currentPort);
        } else {
            toast('✅ Sunucu ayarları kaydedildi!', 'success');
            await loadServerPanel();
        }
    } catch (err) {
        toast(err.message, 'warn');
    } finally {
        btn.disabled = false;
    }
}

async function restartServerNow() {
    if (!window.confirm('KolayPOS web sunucusu ve MariaDB yeniden başlatılsın mı?')) return;
    try {
        const currentPort = parseInt(window.location.port || '80', 10);
        await api('/api/server/restart', { method: 'POST', body: '{}' });
        toast('⏳ Sunucu yeniden başlatılıyor...', 'success');
        await waitForServerAndReconnect(currentPort, currentPort);
    } catch (err) {
        toast(err.message, 'warn');
    }
}

async function waitForServerAndReconnect(targetPort, currentPort) {
    if (targetPort !== currentPort) {
        const nextOrigin = `${window.location.protocol}//${window.location.hostname}:${targetPort}`;
        setTimeout(() => {
            window.location.href = `${nextOrigin}/`;
        }, 2500);
        return;
    }

    for (let i = 0; i < 20; i++) {
        await new Promise(r => setTimeout(r, 750));
        try {
            await fetch('/api/network-info');
            await refreshAll(false);
            await loadServerPanel();
            toast('✅ Sunucu yeniden başlatıldı!', 'success');
            return;
        } catch { }
    }
    toast('Sunucu yeniden başlatılıyor, sayfayı yenileyebilirsiniz.', 'warn');
}

async function downloadServerBackup() {
    try {
        const headers = state.adminPin ? { 'X-Admin-Pin': state.adminPin } : {};
        const res = await fetch('/api/server/backup', { headers });
        if (!res.ok) {
            let msg = 'Yedek alınamadı';
            try { const j = await res.json(); if (j.error) msg = j.error; } catch { }
            throw new Error(msg);
        }
        const blob = await res.blob();
        const cd = res.headers.get('content-disposition') || '';
        const match = cd.match(/filename="?([^";]+)"?/i);
        const fileName = match ? match[1] : `kolaypos_yedek_${Date.now()}.sql`;
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        a.remove();
        URL.revokeObjectURL(url);
        toast(`💾 SQL yedeği indirildi: ${fileName}`, 'success');
        await loadServerPanel();
    } catch (err) {
        toast(err.message, 'warn');
    }
}

function renderTablesManageChips() {
    const box = document.getElementById('settings-tables-chips');
    box.innerHTML = state.tables.map(t => `
        <span class="t-chip">
            ${escapeHtml(t.name)}
            <button title="Masayı Sil" onclick="removeTable(${t.id})">×</button>
        </span>
    `).join('');
}

async function addNewTable() {
    const inp = document.getElementById('txt-new-table');
    const name = inp.value.trim();
    if (!name) return;
    try {
        await api('/api/tables', { method: 'POST', body: JSON.stringify({ name }) });
        inp.value = '';
        toast(`Masa eklendi: ${name}`, 'success');
        await refreshAll(false);
        renderTablesManageChips();
    } catch (err) {
        toast(err.message, 'warn');
    }
}

async function removeTable(id) {
    try {
        await api(`/api/tables/${id}`, { method: 'DELETE' });
        await refreshAll(false);
        renderTablesManageChips();
    } catch (err) {
        toast(err.message, 'warn');
    }
}

async function loadFullMenuForManage() {
    state.allMenu = await api('/api/menu?all=true');
    const cats = [...new Set(state.allMenu.map(m => m.category))];
    document.getElementById('cat-suggestions').innerHTML = cats.map(c => `<option value="${escapeHtml(c)}">`).join('');

    const list = document.getElementById('settings-menu-list');
    list.innerHTML = state.allMenu.map(m => `
        <div class="manage-menu-row" style="${m.available ? '' : 'opacity:0.55;'}">
            <div>
                <strong>${escapeHtml(m.name)}</strong> ${m.available ? '' : '<span class="muted-sm">(Tükendi)</span>'}
                <div class="muted-sm">${escapeHtml(m.category)} • ${escapeHtml(m.station)} • <strong>${formatMoney(m.price)}</strong></div>
            </div>
            <div style="display:flex;gap:6px;flex-wrap:wrap;">
                <button class="btn btn-soft btn-sm" onclick="toggleMenuAvailability(${m.id}, ${!m.available})">${m.available ? 'Pasif Yap' : 'Aktif Et'}</button>
                <button class="btn btn-soft btn-sm" onclick="editMenuItem(${m.id})">Düzenle</button>
                <button class="btn btn-danger-soft btn-sm" onclick="deleteMenuItem(${m.id})">Sil</button>
            </div>
        </div>
    `).join('');
}

async function toggleMenuAvailability(id, available) {
    await api(`/api/menu/${id}/availability`, {
        method: 'POST',
        body: JSON.stringify({ available })
    });
    toast(available ? 'Ürün menüde aktif edildi' : 'Ürün tükendi olarak gizlendi');
    await refreshAll(false);
    await loadFullMenuForManage();
}

function editMenuItem(id) {
    const m = state.allMenu.find(x => x.id === id);
    if (!m) return;
    state.editingMenuItemId = m.id;
    document.getElementById('txt-item-name').value = m.name;
    document.getElementById('txt-item-cat').value = m.category;
    document.getElementById('txt-item-price').value = m.price;
    document.getElementById('sel-item-station').value = m.station || 'Mutfak';
    document.getElementById('txt-item-name').focus();
    toast(`Düzenleniyor: ${m.name}`);
}

async function saveMenuItem() {
    const name = document.getElementById('txt-item-name').value.trim();
    const category = document.getElementById('txt-item-cat').value.trim();
    const price = parseFloat(document.getElementById('txt-item-price').value) || 0;
    const station = document.getElementById('sel-item-station').value;

    if (!name || !category) {
        toast('Ürün adı ve kategori girin', 'warn');
        return;
    }

    await api('/api/menu', {
        method: 'POST',
        body: JSON.stringify({
            id: state.editingMenuItemId || 0,
            name,
            category,
            price,
            station,
            available: true
        })
    });

    state.editingMenuItemId = 0;
    document.getElementById('txt-item-name').value = '';
    document.getElementById('txt-item-price').value = '';
    toast(`✅ Ürün kaydedildi: ${name}`, 'success');
    await refreshAll(false);
    await loadFullMenuForManage();
}

async function deleteMenuItem(id) {
    if (!window.confirm('Bu ürün menüden silinsin mi?')) return;
    await api(`/api/menu/${id}`, { method: 'DELETE' });
    await refreshAll(false);
    await loadFullMenuForManage();
}

// ---------------- YARDIMCILAR ----------------
function round2(n) {
    return Math.round((n + Number.EPSILON) * 100) / 100;
}

function formatMoney(val) {
    return Number(val || 0).toLocaleString('tr-TR', { minimumFractionDigits: 2, maximumFractionDigits: 2 }) + ' ₺';
}

function formatTime(iso) {
    if (!iso) return '--:--';
    const d = new Date(iso);
    if (isNaN(d.getTime())) return '--:--';
    return d.toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
}

function calcElapsedText(iso) {
    if (!iso) return 'Yeni';
    const d = new Date(iso);
    const mins = Math.max(0, Math.floor((Date.now() - d.getTime()) / 60000));
    return mins < 1 ? 'Yeni' : `${mins} dk`;
}

function toast(text, type = 'normal') {
    const box = document.getElementById('toast-box');
    const el = document.createElement('div');
    el.className = `toast ${type}`;
    el.textContent = text;
    box.appendChild(el);
    setTimeout(() => el.remove(), 3200);
}

function playBeep(kind) {
    try {
        const Ctx = window.AudioContext || window.webkitAudioContext;
        if (!Ctx) return;
        const ctx = new Ctx();
        const osc = ctx.createOscillator();
        const gain = ctx.createGain();
        osc.connect(gain);
        gain.connect(ctx.destination);
        osc.type = 'sine';
        osc.frequency.value = kind === 'ready' ? 880 : (kind === 'warn' ? 520 : 660);
        gain.gain.setValueAtTime(0.12, ctx.currentTime);
        gain.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + 0.25);
        osc.start();
        osc.stop(ctx.currentTime + 0.26);
    } catch { }
}

function escapeHtml(s) {
    return String(s ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}

function escapeJs(s) {
    return String(s ?? '').replace(/\\/g, '\\\\').replace(/'/g, "\\'");
}
