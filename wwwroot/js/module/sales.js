// Sales module functionality
const SalesModule = (function () {
    let cartItems = [];
    let allItems = [];
    let paperItemsById = {};
    let laminationItemsById = {};
    let wholesaleCarbonlessItemsById = {};
    let wholesaleNewsprintItemsById = {};
    let servicePrices = {};
    const defaultWholesalePrices = {
        // Bond Paper (1x standard quotation per booklet)
        'Bond Paper 1/4 Long 50X2': 50.00,
        'Bond Paper 1/4 Long 50X3': 55.00,
        'Bond Paper 1/4 Long 50X4': 70.00,
        'Bond Paper 1/4 Long 50X5': 80.00,
        'Bond Paper 1/4 Long 50X2 (100+)': 45.00,
        'Bond Paper 1/4 Long 50X3 (100+)': 55.00,
        'Bond Paper 1/4 Long 50X4 (100+)': 60.00,
        'Bond Paper 1/4 Long 50X5 (100+)': 75.00,
        'Bond Paper 1/3 Long 50X2': 55.00,
        'Bond Paper 1/3 Long 50X3': 60.00,
        'Bond Paper 1/3 Long 50X4': 70.00,
        'Bond Paper 1/3 Long 50X5': 90.00,
        'Bond Paper 1/3 Long 50X2 (100+)': 55.00,
        'Bond Paper 1/3 Long 50X3 (100+)': 60.00,
        'Bond Paper 1/3 Long 50X4 (100+)': 75.00,
        'Bond Paper 1/3 Long 50X5 (100+)': 90.00,
        'Bond Paper 1/2 Short 50X2': 80.00,
        'Bond Paper 1/2 Short 50X3': 85.00,
        'Bond Paper 1/2 Short 50X4': 90.00,
        'Bond Paper 1/2 Short 50X5': 125.00,
        'Bond Paper 1/2 Short 50X2 (100+)': 70.00,
        'Bond Paper 1/2 Short 50X3 (100+)': 75.00,
        'Bond Paper 1/2 Short 50X4 (100+)': 85.00,
        'Bond Paper 1/2 Short 50X5 (100+)': 120.00,
        'Bond Paper 1/2 Long 50X2': 85.00,
        'Bond Paper 1/2 Long 50X3': 95.00,
        'Bond Paper 1/2 Long 50X4': 110.00,
        'Bond Paper 1/2 Long 50X5': 125.00,
        'Bond Paper 1/2 Long 50X2 (100+)': 75.00,
        'Bond Paper 1/2 Long 50X3 (100+)': 90.00,
        'Bond Paper 1/2 Long 50X4 (100+)': 105.00,
        'Bond Paper 1/2 Long 50X5 (100+)': 130.00,
        'Bond Paper 1 Whole Short 50X2': 150.00,
        'Bond Paper 1 Whole Short 50X3': 175.00,
        'Bond Paper 1 Whole Short 50X4': 200.00,
        'Bond Paper 1 Whole Short 50X5': 255.00,
        'Bond Paper 1 Whole Short 50X2 (100+)': 145.00,
        'Bond Paper 1 Whole Short 50X3 (100+)': 170.00,
        'Bond Paper 1 Whole Short 50X4 (100+)': 193.00,
        'Bond Paper 1 Whole Short 50X5 (100+)': 250.00,
        // Carbonless Paper (2x of Bond Paper per booklet)
        'Carbonless 1/4 Long 50X2': 100.00,
        'Carbonless 1/4 Long 50X3': 110.00,
        'Carbonless 1/4 Long 50X4': 140.00,
        'Carbonless 1/4 Long 50X5': 160.00,
        'Carbonless 1/4 Long 50X2 (100+)': 90.00,
        'Carbonless 1/4 Long 50X3 (100+)': 110.00,
        'Carbonless 1/4 Long 50X4 (100+)': 120.00,
        'Carbonless 1/4 Long 50X5 (100+)': 150.00,
        'Carbonless 1/3 Long 50X2': 110.00,
        'Carbonless 1/3 Long 50X3': 120.00,
        'Carbonless 1/3 Long 50X4': 140.00,
        'Carbonless 1/3 Long 50X5': 180.00,
        'Carbonless 1/3 Long 50X2 (100+)': 110.00,
        'Carbonless 1/3 Long 50X3 (100+)': 120.00,
        'Carbonless 1/3 Long 50X4 (100+)': 150.00,
        'Carbonless 1/3 Long 50X5 (100+)': 180.00,
        'Carbonless 1/2 Short 50X2': 160.00,
        'Carbonless 1/2 Short 50X3': 170.00,
        'Carbonless 1/2 Short 50X4': 180.00,
        'Carbonless 1/2 Short 50X5': 250.00,
        'Carbonless 1/2 Short 50X2 (100+)': 140.00,
        'Carbonless 1/2 Short 50X3 (100+)': 150.00,
        'Carbonless 1/2 Short 50X4 (100+)': 170.00,
        'Carbonless 1/2 Short 50X5 (100+)': 240.00,
        'Carbonless 1/2 Long 50X2': 170.00,
        'Carbonless 1/2 Long 50X3': 190.00,
        'Carbonless 1/2 Long 50X4': 220.00,
        'Carbonless 1/2 Long 50X5': 250.00,
        'Carbonless 1/2 Long 50X2 (100+)': 150.00,
        'Carbonless 1/2 Long 50X3 (100+)': 180.00,
        'Carbonless 1/2 Long 50X4 (100+)': 210.00,
        'Carbonless 1/2 Long 50X5 (100+)': 260.00,
        'Carbonless 1 Whole Short 50X2': 300.00,
        'Carbonless 1 Whole Short 50X3': 350.00,
        'Carbonless 1 Whole Short 50X4': 400.00,
        'Carbonless 1 Whole Short 50X5': 510.00,
        'Carbonless 1 Whole Short 50X2 (100+)': 290.00,
        'Carbonless 1 Whole Short 50X3 (100+)': 340.00,
        'Carbonless 1 Whole Short 50X4 (100+)': 386.00,
        'Carbonless 1 Whole Short 50X5 (100+)': 500.00,
        // Newsprint (Internal Company Forms — per ream)
        'Newsprint - Short': 350.00,
        'Newsprint - Long': 420.00
    };
    const carbonlessBookletSizes = ['1/4 Long', '1/3 Long', '1/2 Short', '1/2 Long', '1 Whole Short'];
    const carbonlessPlies = ['50X2', '50X3', '50X4', '50X5'];
    let servicePricesLoaded = false;
    let currentServiceType = null;
    let currentServiceDetails = null;
    let isSubmittingSale = false;
    let pendingIdempotencyKey = null;

    // Initialize sales module
    function initializeSales() {
        loadServicePrices();
        setupEventHandlers();
        setupPaymentMethodHandlers();
        setupServiceHandlers();
        setupPrintingPriceEditor();
        setupLaminationPriceEditor();
        setupWholesalePriceEditor();
        updatePaperSheetDisplay();
        updateCarbonlessColorFieldsByPly();
        updateWholesaleDisplays();
        currentServiceType = $('#serviceType').val() || 'Printing';
        $('#serviceType').trigger('change');
    }

    function generateIdempotencyKey() {
        if (window.crypto && typeof window.crypto.randomUUID === 'function') {
            return window.crypto.randomUUID();
        }
        return 'sale-' + Date.now() + '-' + Math.random().toString(36).substring(2, 12);
    }

    function resetPendingSubmissionKey() {
        if (!isSubmittingSale) {
            pendingIdempotencyKey = null;
        }
    }

    function cancelTransactionToListing() {
        cartItems = [];
        pendingIdempotencyKey = null;
        currentServiceType = 'Printing';
        $('#serviceType').val('Printing');
        $('#printingSectionTitle').text('Printing Details');
        $('#paperColorCol').show();
        $('#laminationSection').slideUp();
        $('#wholesalePrintingSection').slideUp();
        $('#printingSection').slideDown();
        $('#paperItem').val('');
        $('#paperTypeInfo').val('');
        $('#paperColor').val('');
        $('#pageCount').val(1);
        $('#copies').val(1);
        updatePaperSheetDisplay();
        $('#wholesaleType').val('Bond Paper');
        $('#wholesaleCarbonlessFields').show();
        $('#wholesaleNewsprintFields').hide();
        $('#wholesalePaperSize').val('1/4 Long');
        $('#wholesalePly').val('50X2');
        $('#wholesaleQuantity').val(10);
        $('#wholesaleTopColor').val('White');
        $('#wholesaleMiddle1Color').val('');
        $('#wholesaleMiddle2Color').val('');
        $('#wholesaleMiddle3Color').val('');
        $('#wholesaleBottomColor').val('Yellow');
        updateCarbonlessColorFieldsByPly();
        $('#wholesaleNewsprintForm').val('');
        $('#wholesaleNewsprintItem').val('');
        $('#wholesaleNewsprintSize').val('Short');
        $('#wholesaleNewsprintQuantity').val(1);
        updateWholesaleDisplays();
        $('#laminationItem').val('');
        $('#laminationSize').val('');
        $('#laminationPriceDisplay').val('₱0.00');
        $('#laminationQuantity').val(1);
        $('input[name="paymentMethod"]').prop('checked', false);
        $('#cashMethod').prop('checked', true);
        $('#creditFields').slideUp();
        $('#clientName').val('');
        $('#dueDate').val('');
        updateTotalAmount();
        togglePaymentMethodSection();
        updatePrintColorLabels('Printing');
        loadPaperItems('Printing');
        displayCartItems();
    }

    function resetSaleForm() {
        cancelTransactionToListing();
    }

    function calculatePaperSheets(pageCount, copies, printSide) {
        const sheetsPerCopy = printSide === 'Back-to-Back' ? Math.ceil(pageCount / 2) : pageCount;
        return sheetsPerCopy * copies;
    }

    function updatePaperSheetDisplay() {
        const pageCount = Number($('#pageCount').val()) || 0;
        const copies = Number($('#copies').val()) || 0;
        const sheets = pageCount > 0 && copies > 0
            ? calculatePaperSheets(pageCount, copies, $('#printSide').val())
            : 0;
        $('#paperNeeded').val(`${sheets} sheet${sheets === 1 ? '' : 's'}`);
    }

    // Load trusted service prices from server database
    function loadServicePrices() {
        servicePricesLoaded = false;
        $.ajax({
            url: '/Sales/GetServicePrices',
            type: 'GET',
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading service prices:', data.error);
                    return;
                }

                if (!Array.isArray(data)) {
                    console.error('Invalid service prices format received:', data);
                    return;
                }

                const loadedPrices = {};
                data.forEach(item => {
                    const type = item.serviceType ?? item.ServiceType;
                    const option = item.optionKey ?? item.OptionKey;
                    const price = parseFloat(item.unitPrice ?? item.UnitPrice);
                    if (type && option && Number.isFinite(price) && price > 0) {
                        loadedPrices[`${type}:${option}`] = price;
                    }
                });

                servicePrices = loadedPrices;
                servicePricesLoaded = true;
                if (currentServiceType === 'Printing' || currentServiceType === 'Photocopy') {
                    updatePrintColorLabels(currentServiceType);
                }
                updateWholesalePrintColorLabels();
                updateWholesaleNewsprintSizeLabels();
                updateWholesaleDisplays();
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading service prices:', status, error);
            }
        });
    }

    function selectOrAddOption($select, value) {
        const trimmed = (value || '').trim();
        if (!trimmed || !$select || $select.length === 0) {
            return;
        }
        let matchedValue = null;
        $select.find('option').each(function () {
            if (($(this).val() || '').trim().toLowerCase() === trimmed.toLowerCase()) {
                matchedValue = $(this).val();
                return false;
            }
        });
        if (matchedValue === null) {
            $select.append($('<option></option>').val(trimmed).text(trimmed));
            matchedValue = trimmed;
        }
        $select.val(matchedValue);
    }

    function updateLaminationPriceDisplay(unitPrice) {
        const numericPrice = parseFloat(unitPrice);
        if (Number.isFinite(numericPrice) && numericPrice > 0) {
            $('#laminationPriceDisplay').val(`₱${numericPrice.toFixed(2)}`);
        } else {
            $('#laminationPriceDisplay').val('₱0.00');
        }
    }

    // Setup service type change handlers
    function setupServiceHandlers() {
        $('#pageCount, #copies, #printSide').on('input change', updatePaperSheetDisplay);

        $('#paperItem').on('change', function () {
            const selectedId = String($(this).val() || '');
            const item = paperItemsById[selectedId];
            if (!item) {
                $('#paperTypeInfo').val('');
                $('#paperColor').val('');
                return;
            }
            if (item.size) {
                selectOrAddOption($('#paperSize'), item.size);
            }
            $('#paperTypeInfo').val(item.paperType || '');
            $('#paperColor').val(currentServiceType === 'Photocopy' ? '' : (item.color || ''));
        });

        $('#laminationItem').on('change', function () {
            const selectedId = String($(this).val() || '');
            const item = laminationItemsById[selectedId];
            if (!item) {
                $('#laminationSize').val('');
                updateLaminationPriceDisplay(0);
                return;
            }
            const $matchingSizeOpt = $('#laminationSize option').filter(function () {
                return String($(this).attr('data-item-id') || '') === selectedId;
            }).first();
            if ($matchingSizeOpt.length > 0) {
                $('#laminationSize').val($matchingSizeOpt.val());
            } else if (item.size) {
                selectOrAddOption($('#laminationSize'), item.size);
            }
            updateLaminationPriceDisplay(item.unitPrice);
        });

        $('#laminationSize').on('change', function () {
            const $selectedOpt = $(this).find('option:selected');
            const itemId = String($selectedOpt.attr('data-item-id') || '');
            const optPrice = parseFloat($selectedOpt.attr('data-price'));
            if (itemId && laminationItemsById[itemId]) {
                $('#laminationItem').val(itemId);
                updateLaminationPriceDisplay(laminationItemsById[itemId].unitPrice);
            } else if (Number.isFinite(optPrice) && optPrice > 0) {
                updateLaminationPriceDisplay(optPrice);
            } else {
                updateLaminationPriceDisplay(0);
            }
        });

        $('#serviceType').on('change', function () {
            const serviceType = $(this).val();
            currentServiceType = serviceType;

            // Show/hide service sections without clearing existing cart items
            if (serviceType === 'Printing' || serviceType === 'Photocopy') {
                $('#printingSectionTitle').text(serviceType === 'Photocopy' ? 'Photocopy Details' : 'Printing Details');
                $('#paperColorCol').toggle(serviceType === 'Printing');
                if (serviceType === 'Photocopy') {
                    $('#paperColor').val('');
                }
                $('#printingSection').slideDown();
                $('#laminationSection').slideUp();
                $('#wholesalePrintingSection').slideUp();
                updatePrintColorLabels(serviceType);
                loadPaperItems(serviceType);
            } else if (serviceType === 'Lamination') {
                $('#laminationSection').slideDown();
                $('#printingSection').slideUp();
                $('#wholesalePrintingSection').slideUp();
                loadLaminationItems();
            } else if (serviceType === 'Wholesale Printing Service') {
                $('#printingSection').slideUp();
                $('#laminationSection').slideUp();
                $('#wholesalePrintingSection').slideDown();
                updateWholesalePrintColorLabels();
                updateWholesaleNewsprintSizeLabels();
                loadWholesalePaperItems($('#wholesaleType').val() || 'Carbonless Print');
                updateWholesaleDisplays();
            }

            displayCartItems();
        });

        $('#wholesaleType').on('change', function () {
            const wholesaleType = $(this).val();
            if (wholesaleType === 'Newsprint') {
                $('#wholesaleCarbonlessFields').hide();
                $('#wholesaleNewsprintFields').show();
            } else {
                $('#wholesaleNewsprintFields').hide();
                $('#wholesaleCarbonlessFields').show();
            }
            loadWholesalePaperItems(wholesaleType);
            updateWholesaleDisplays();
        });

        $('#wholesalePaperSize').on('change', function () {
            updateWholesaleDisplays();
        });

        $('#wholesalePly').on('change', function () {
            updateCarbonlessColorFieldsByPly();
            updateWholesaleDisplays();
        });

        $(document).on('click', '.wholesale-booklet-preset', function () {
            const qty = parseInt($(this).attr('data-qty'), 10);
            if (Number.isInteger(qty) && qty >= 1) {
                $('#wholesaleQuantity').val(qty);
                updateWholesaleDisplays();
            }
        });

        $('#wholesaleNewsprintItem').on('change', function () {
            const selectedId = String($(this).val() || '');
            const item = wholesaleNewsprintItemsById[selectedId];
            if (item && item.size) {
                selectOrAddOption($('#wholesaleNewsprintSize'), item.size);
            }
            updateWholesaleDisplays();
        });

        $('#wholesaleQuantity, #wholesaleNewsprintSize, #wholesaleNewsprintQuantity')
            .on('input change', updateWholesaleDisplays);
    }

    function updateCarbonlessColorFieldsByPly() {
        const plyCount = getPlyMultiplier($('#wholesalePly').val() || '50X2');
        const $top = $('#wholesaleTopColor');
        const $middle1 = $('#wholesaleMiddle1Color');
        const $middle2 = $('#wholesaleMiddle2Color');
        const $middle3 = $('#wholesaleMiddle3Color');
        const $bottom = $('#wholesaleBottomColor');

        $top.prop('disabled', false);
        $bottom.prop('disabled', false);

        const middleFields = [
            { $el: $middle1, minPly: 3 },
            { $el: $middle2, minPly: 4 },
            { $el: $middle3, minPly: 5 }
        ];

        middleFields.forEach(({ $el, minPly }) => {
            if (plyCount >= minPly) {
                $el.prop('disabled', false);
                if (!$el.val()) {
                    $el.val('N/A');
                }
            } else {
                $el.val('');
                $el.prop('disabled', true);
            }
        });
    }

    function formatCarbonlessColorSummary(details) {
        const parts = [`Top: ${details.TopColor}`];
        if (details.Middle1Color) parts.push(`Mid1: ${details.Middle1Color}`);
        if (details.Middle2Color) parts.push(`Mid2: ${details.Middle2Color}`);
        if (details.Middle3Color) parts.push(`Mid3: ${details.Middle3Color}`);
        parts.push(`Bottom: ${details.BottomColor}`);
        return parts.join(', ');
    }

    function buildWholesaleBookletOptionKey(wholesaleType, size, ply, quantity) {
        const matchedSize = carbonlessBookletSizes.find(s => s.toLowerCase() === (size || '').trim().toLowerCase()) || '1/4 Long';
        const matchedPly = carbonlessPlies.find(p => p.toLowerCase() === (ply || '').trim().toLowerCase()) || '50X2';
        const prefix = String(wholesaleType || '').trim().toLowerCase() === 'bond paper' ? 'Bond Paper' : 'Carbonless';
        return Number(quantity) >= 100
            ? `${prefix} ${matchedSize} ${matchedPly} (100+)`
            : `${prefix} ${matchedSize} ${matchedPly}`;
    }

    function calculateWholesaleBookletConsumption(size, quantity) {
        const normalized = String(size || '').trim().toLowerCase();
        let basePaperSize = 'Long';
        let outs = 1;
        if (normalized === '1/4 long') {
            basePaperSize = 'Long';
            outs = 4;
        } else if (normalized === '1/3 long') {
            basePaperSize = 'Long';
            outs = 3;
        } else if (normalized === '1/2 short') {
            basePaperSize = 'Short';
            outs = 2;
        } else if (normalized === '1/2 long') {
            basePaperSize = 'Long';
            outs = 2;
        } else if (normalized === '1 whole short') {
            basePaperSize = 'Short';
            outs = 1;
        }

        const qty = Number(quantity) || 0;
        if (qty <= 0) {
            return { basePaperSize, outs, sheetsPerColor: 0, reamsPerColor: 0 };
        }
        const sheetsPerColor = Math.ceil((qty * 50) / outs);
        const reamsPerColor = Math.round((sheetsPerColor / 500) * 10000) / 10000;
        return { basePaperSize, outs, sheetsPerColor, reamsPerColor };
    }

    function getPlyMultiplier(ply) {
        switch ((ply || '').toUpperCase()) {
            case '50X2': return 2;
            case '50X3': return 3;
            case '50X4': return 4;
            case '50X5': return 5;
            default: return 2;
        }
    }

    function getWholesaleUnitPrice(optionKey) {
        const loaded = servicePrices[`Wholesale Printing Service:${optionKey}`];
        if (Number.isFinite(loaded) && loaded > 0) {
            return loaded;
        }
        return defaultWholesalePrices[optionKey] || 0;
    }

    function updateWholesalePrintColorLabels() {
        // Carbonless booklet pricing uses the quotation table per booklet.
    }

    function updateWholesaleNewsprintSizeLabels() {
        const shortPrice = getWholesaleUnitPrice('Newsprint - Short');
        const longPrice = getWholesaleUnitPrice('Newsprint - Long');
        $('#wholesaleNewsprintSize option[value="Short"]').text(`Short — ₱${shortPrice.toFixed(2)}`);
        $('#wholesaleNewsprintSize option[value="Long"]').text(`Long — ₱${longPrice.toFixed(2)}`);
    }

    function updateWholesaleDisplays() {
        const wholesaleType = $('#wholesaleType').val() || 'Bond Paper';
        const carbSize = $('#wholesalePaperSize').val() || '1/4 Long';
        const carbPly = $('#wholesalePly').val() || '50X2';
        const wholesaleQty = Number($('#wholesaleQuantity').val()) || 0;
        const bookletOptionKey = buildWholesaleBookletOptionKey(wholesaleType, carbSize, carbPly, wholesaleQty);
        const bookletUnitPrice = getWholesaleUnitPrice(bookletOptionKey);

        $('.wholesale-booklet-preset').each(function () {
            const presetQty = parseInt($(this).attr('data-qty'), 10);
            $(this).toggleClass('active btn-secondary text-white', presetQty === wholesaleQty);
            $(this).toggleClass('btn-outline-secondary', presetQty !== wholesaleQty);
        });

        $('#wholesaleUnitPriceDisplay').val(`₱${(Number.isFinite(bookletUnitPrice) && bookletUnitPrice > 0 ? bookletUnitPrice : 0).toFixed(2)}`);
        const estimatedTotal = wholesaleQty > 0 ? Math.round((bookletUnitPrice * wholesaleQty) * 100) / 100 : 0;
        $('#wholesaleEstimatedTotal').val(`₱${(Number.isFinite(estimatedTotal) && estimatedTotal > 0 ? estimatedTotal : 0).toFixed(2)}`);

        const consumption = calculateWholesaleBookletConsumption(carbSize, wholesaleQty);
        $('#wholesalePaperConsumptionDisplay').val(
            consumption.sheetsPerColor > 0
                ? `${consumption.sheetsPerColor.toLocaleString()} pcs (${consumption.reamsPerColor.toFixed(2)} ream) — ${consumption.basePaperSize}`
                : `0 pcs (0.00 ream) — ${consumption.basePaperSize}`
        );

        const newsprintSize = $('#wholesaleNewsprintSize').val() || 'Short';
        const newsprintQty = Number($('#wholesaleNewsprintQuantity').val()) || 0;
        const newsprintPrice = getWholesaleUnitPrice(`Newsprint - ${newsprintSize}`);
        $('#wholesaleNewsprintPriceDisplay').val(`₱${newsprintPrice.toFixed(2)}`);
        const newsprintTotal = Math.round((newsprintPrice * newsprintQty) * 100) / 100;
        $('#wholesaleNewsprintEstimatedTotal').val(`₱${(Number.isFinite(newsprintTotal) && newsprintTotal > 0 ? newsprintTotal : 0).toFixed(2)}`);
    }

    function loadWholesalePaperItems(wholesaleType) {
        if (wholesaleType !== 'Newsprint') {
            return;
        }
        const targetType = 'Newsprint';
        const $targetSelect = $('#wholesaleNewsprintItem');
        const placeholder = 'Select Newsprint Paper (Optional)';

        $.ajax({
            url: '/Sales/GetWholesalePaperItems',
            type: 'GET',
            data: { wholesaleType: targetType },
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading wholesale paper items:', data.error);
                    $targetSelect.html('<option value="">Error: ' + data.error + '</option>');
                    return;
                }

                if (targetType === 'Newsprint') {
                    wholesaleNewsprintItemsById = {};
                } else {
                    wholesaleCarbonlessItemsById = {};
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $targetSelect.html(`<option value="">${placeholder}</option>`);
                    return;
                }

                data.forEach(item => {
                    const id = String(item.itemId ?? item.ItemID ?? '');
                    if (!id) {
                        return;
                    }
                    const entry = {
                        itemId: id,
                        itemName: item.itemName ?? item.ItemName ?? '',
                        paperType: item.paperType ?? item.PaperType ?? '',
                        size: item.size ?? item.Size ?? '',
                        layer: item.layer ?? item.Layer ?? '',
                        color: item.color ?? item.Color ?? '',
                        quantity: item.quantity ?? item.Quantity ?? 0
                    };
                    if (targetType === 'Newsprint') {
                        wholesaleNewsprintItemsById[id] = entry;
                    } else {
                        wholesaleCarbonlessItemsById[id] = entry;
                    }
                });

                const options = `<option value="">${placeholder}</option>` +
                    data.map(item => {
                        const id = item.itemId ?? item.ItemID ?? '';
                        const name = item.itemName ?? item.ItemName ?? '';
                        const stock = item.quantity ?? item.Quantity ?? 0;
                        return `<option value="${id}">${name} (Stock: ${stock})</option>`;
                    }).join('');

                $targetSelect.html(options);
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading wholesale paper items:', error);
                $targetSelect.html('<option value="">Error loading papers</option>');
            }
        });
    }

    function setupWholesalePriceEditor() {
        $('#editWholesalePrices').on('click', function () {
            const $rows = $('#wholesalePriceRows').empty();
            Object.keys(defaultWholesalePrices).forEach(optionKey => {
                const price = getWholesaleUnitPrice(optionKey);
                const $row = $('<tr>');
                $('<td>').text(optionKey).appendTo($row);
                $('<td>').append(
                    $('<input>', {
                        type: 'number',
                        class: 'form-control wholesale-service-price',
                        min: '0.01',
                        max: '999999.99',
                        step: '0.01',
                        required: true,
                        value: price.toFixed(2)
                    }).attr('data-option-key', optionKey)
                ).appendTo($row);
                $rows.append($row);
            });

            $('#wholesalePriceError').addClass('d-none').text('');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('editWholesalePricesModal')).show();
        });

        $('#saveWholesalePrices').on('click', function () {
            const updates = $('#wholesalePriceRows .wholesale-service-price').map(function () {
                return {
                    ServiceType: 'Wholesale Printing Service',
                    OptionKey: $(this).attr('data-option-key'),
                    UnitPrice: Number($(this).val())
                };
            }).get();

            if (updates.length === 0 || updates.some(update =>
                !Number.isFinite(update.UnitPrice) || update.UnitPrice < 0.01 || update.UnitPrice > 999999.99)) {
                $('#wholesalePriceError').removeClass('d-none').text('Enter a valid price of at least ₱0.01 for each option.');
                return;
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const $saveButton = $(this).prop('disabled', true);

            $.ajax({
                url: '/Sales/UpdateWholesalePrices',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: { 'RequestVerificationToken': token },
                data: JSON.stringify(updates),
                dataType: 'json',
                success: function (response) {
                    if (!response.success) {
                        $('#wholesalePriceError').removeClass('d-none').text(response.message || 'Unable to update prices.');
                        return;
                    }

                    updates.forEach(update => {
                        servicePrices[`Wholesale Printing Service:${update.OptionKey}`] = update.UnitPrice;
                    });
                    updateWholesaleNewsprintSizeLabels();
                    updateWholesaleDisplays();
                    refreshWholesaleCartPrices();
                    bootstrap.Modal.getInstance(document.getElementById('editWholesalePricesModal')).hide();
                    loadServicePrices();
                    alert(response.message);
                },
                error: function (xhr) {
                    const message = xhr.responseJSON?.message || 'Unable to update prices.';
                    $('#wholesalePriceError').removeClass('d-none').text(message);
                },
                complete: function () {
                    $saveButton.prop('disabled', false);
                }
            });
        });
    }

    function refreshWholesaleCartPrices() {
        let changed = false;
        cartItems.forEach(item => {
            if (item.ServiceType !== 'Wholesale Printing Service' || !item.ServiceDetails) {
                return;
            }

            if (item.ServiceDetails.WholesaleType === 'Bond Paper' || item.ServiceDetails.WholesaleType === 'Carbonless Print') {
                const optionKey = buildWholesaleBookletOptionKey(
                    item.ServiceDetails.WholesaleType,
                    item.ServiceDetails.PaperSize,
                    item.ServiceDetails.Ply,
                    item.Quantity);
                const unitPrice = getWholesaleUnitPrice(optionKey);
                if (Number.isFinite(unitPrice) && unitPrice > 0) {
                    item.UnitPrice = unitPrice;
                    item.ServiceDetails.WholesaleOptionKey = optionKey;
                    item.ServiceDetails.WholesaleUnitPrice = unitPrice;
                    item.Total = Math.round(unitPrice * item.Quantity * 100) / 100;
                    changed = true;
                }
            } else if (item.ServiceDetails.WholesaleType === 'Newsprint') {
                const unitPrice = getWholesaleUnitPrice(item.ServiceDetails.WholesaleOptionKey);
                if (Number.isFinite(unitPrice) && unitPrice > 0) {
                    item.UnitPrice = unitPrice;
                    item.ServiceDetails.WholesaleUnitPrice = unitPrice;
                    item.Total = Math.round(unitPrice * item.Quantity * 100) / 100;
                    changed = true;
                }
            }
        });

        if (changed) {
            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
        }
    }

    function setupPrintingPriceEditor() {
        $('#editPrintingPrices').on('click', function () {
            if (!servicePricesLoaded) {
                alert('Service prices are still loading. Please try again in a moment.');
                loadServicePrices();
                return;
            }

            const $rows = $('#printingPriceRows').empty();
            ['Printing', 'Photocopy'].forEach(serviceType => {
                $('#printColor option').each(function () {
                    const optionKey = $(this).val();
                    const price = servicePrices[`${serviceType}:${optionKey}`];
                    if (!Number.isFinite(price)) {
                        return;
                    }

                    const $row = $('<tr>');
                    $('<td>').text(serviceType).appendTo($row);
                    $('<td>').text($(this).text().replace(/\s+\(₱[\d,.]+\s*\/ page\)$/, '')).appendTo($row);
                    $('<td>').append(
                        $('<input>', {
                            type: 'number',
                            class: 'form-control printing-service-price',
                            min: '0.01',
                            max: '999999.99',
                            step: '0.01',
                            required: true,
                            value: price.toFixed(2)
                        }).attr('data-service-type', serviceType).attr('data-option-key', optionKey)
                    ).appendTo($row);
                    $rows.append($row);
                });
            });

            $('#printingPriceError').addClass('d-none').text('');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('editPrintingPricesModal')).show();
        });

        $('#savePrintingPrices').on('click', function () {
            const updates = $('#printingPriceRows .printing-service-price').map(function () {
                return {
                    ServiceType: $(this).attr('data-service-type'),
                    OptionKey: $(this).attr('data-option-key'),
                    UnitPrice: Number($(this).val())
                };
            }).get();

            if (updates.length === 0 || updates.some(update =>
                !Number.isFinite(update.UnitPrice) || update.UnitPrice < 0.01 || update.UnitPrice > 999999.99)) {
                $('#printingPriceError').removeClass('d-none').text('Enter a valid price of at least ₱0.01 for each option.');
                return;
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const $saveButton = $(this).prop('disabled', true);
            $.ajax({
                url: '/Sales/UpdatePrintingPrices',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: { 'RequestVerificationToken': token },
                data: JSON.stringify(updates),
                dataType: 'json',
                success: function (response) {
                    if (!response.success) {
                        $('#printingPriceError').removeClass('d-none').text(response.message || 'Unable to update prices.');
                        return;
                    }

                    updates.forEach(update => {
                        servicePrices[`${update.ServiceType}:${update.OptionKey}`] = update.UnitPrice;
                    });
                    if (currentServiceType === 'Printing' || currentServiceType === 'Photocopy') {
                        updatePrintColorLabels(currentServiceType);
                    }
                    refreshPrintingCartPrices();
                    bootstrap.Modal.getInstance(document.getElementById('editPrintingPricesModal')).hide();
                    loadServicePrices();
                    alert(response.message);
                },
                error: function (xhr) {
                    const message = xhr.responseJSON?.message || 'Unable to update prices.';
                    $('#printingPriceError').removeClass('d-none').text(message);
                },
                complete: function () {
                    $saveButton.prop('disabled', false);
                }
            });
        });
    }

    function refreshPrintingCartPrices() {
        let changed = false;
        cartItems.forEach(item => {
            if (item.ServiceType !== 'Printing' && item.ServiceType !== 'Photocopy') {
                return;
            }

            const updatedPrice = calculateServicePrice(item.ServiceType, 1, item.ServiceDetails);
            if (Number.isFinite(updatedPrice) && updatedPrice > 0) {
                item.UnitPrice = updatedPrice;
                item.Total = updatedPrice;
                changed = true;
            }
        });

        if (changed) {
            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
        }
    }

    function setupLaminationPriceEditor() {
        $('#editLaminationPrice').on('click', function () {
            const items = Object.values(laminationItemsById);
            if (items.length === 0) {
                alert('No lamination items available to edit.');
                loadLaminationItems();
                return;
            }

            const $rows = $('#laminationPriceRows').empty();
            items.forEach(item => {
                const $row = $('<tr>');
                $('<td>').text(item.itemName || '').appendTo($row);
                $('<td>').text(item.size || '-').appendTo($row);
                $('<td>').append(
                    $('<input>', {
                        type: 'number',
                        class: 'form-control lamination-item-price',
                        min: '0.01',
                        max: '999999.99',
                        step: '0.01',
                        required: true,
                        value: (Number.isFinite(item.unitPrice) ? item.unitPrice : 0).toFixed(2)
                    }).attr('data-item-id', item.itemId)
                ).appendTo($row);
                $rows.append($row);
            });

            $('#laminationPriceError').addClass('d-none').text('');
            bootstrap.Modal.getOrCreateInstance(document.getElementById('editLaminationPriceModal')).show();
        });

        $('#saveLaminationPrice').on('click', function () {
            const updates = $('#laminationPriceRows .lamination-item-price').map(function () {
                return {
                    ItemID: parseInt($(this).attr('data-item-id'), 10),
                    UnitPrice: Number($(this).val())
                };
            }).get();

            if (updates.length === 0 || updates.some(update =>
                !Number.isInteger(update.ItemID) || update.ItemID <= 0 ||
                !Number.isFinite(update.UnitPrice) || update.UnitPrice < 0.01 || update.UnitPrice > 999999.99)) {
                $('#laminationPriceError').removeClass('d-none').text('Enter a valid price of at least ₱0.01 for each option.');
                return;
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const $saveButton = $(this).prop('disabled', true);
            const previouslySelectedItemId = String($('#laminationItem').val() || '');

            $.ajax({
                url: '/Sales/UpdateLaminationPrice',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: { 'RequestVerificationToken': token },
                data: JSON.stringify(updates),
                dataType: 'json',
                success: function (response) {
                    if (!response.success) {
                        $('#laminationPriceError').removeClass('d-none').text(response.message || 'Unable to update prices.');
                        return;
                    }

                    const updatedPriceById = {};
                    updates.forEach(update => {
                        const key = String(update.ItemID);
                        updatedPriceById[key] = update.UnitPrice;
                        if (laminationItemsById[key]) {
                            laminationItemsById[key].unitPrice = update.UnitPrice;
                        }
                    });

                    // Reflect updated prices in any Lamination lines currently in the cart
                    let changed = false;
                    cartItems.forEach(item => {
                        if (item.ServiceType === 'Lamination' && item.ServiceDetails) {
                            const idKey = String(item.ServiceDetails.LaminationItemId || '');
                            if (idKey && Number.isFinite(updatedPriceById[idKey])) {
                                item.UnitPrice = updatedPriceById[idKey];
                                item.ServiceDetails.UnitPrice = updatedPriceById[idKey];
                                item.Total = Math.round(item.UnitPrice * item.Quantity * 100) / 100;
                                changed = true;
                            }
                        }
                    });
                    if (changed) {
                        resetPendingSubmissionKey();
                        displayCartItems();
                        updateTotalAmount();
                    }

                    bootstrap.Modal.getInstance(document.getElementById('editLaminationPriceModal')).hide();

                    // Refresh Lamination Details dropdowns & Price field while preserving current selection
                    loadLaminationItems(previouslySelectedItemId);
                    alert(response.message);
                },
                error: function (xhr) {
                    const message = xhr.responseJSON?.message || 'Unable to update prices.';
                    $('#laminationPriceError').removeClass('d-none').text(message);
                },
                complete: function () {
                    $saveButton.prop('disabled', false);
                }
            });
        });
    }

    // Update Color / Coverage dropdown labels with role-specific Printing vs Photocopy rates
    function updatePrintColorLabels(serviceType) {
        const tierLabels = {
            'Black & White': 'Black & White',
            'Colored - Low': 'Colored – Low / Partial (Text or Small Logo, ≤25%)',
            'Colored - Medium': 'Colored – Medium / Half Page (~50%)',
            'Colored - Full': 'Colored – Full / Heavy Graphic (75%–100%)'
        };

        $('#printColor option').each(function () {
            const key = $(this).val();
            const baseLabel = tierLabels[key] || key;
            const rate = servicePrices[`${serviceType}:${key}`];
            if (Number.isFinite(rate) && rate > 0) {
                $(this).text(`${baseLabel} (₱${rate.toFixed(2)} / page)`);
            } else {
                $(this).text(baseLabel);
            }
        });
    }

    // Load paper items strictly matching Printing or Photocopy inventory category
    function loadPaperItems(serviceType) {
        const targetService = serviceType || currentServiceType || 'Printing';
        paperItemsById = {};
        $('#paperTypeInfo').val('');
        $('#paperColor').val('');

        $.ajax({
            url: '/Sales/GetPaperItems',
            type: 'GET',
            data: { serviceType: targetService },
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading paper items:', data.error);
                    $('#paperItem').html('<option value="">Error: ' + data.error + '</option>');
                    return;
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $('#paperItem').html('<option value="">No items available for ' + targetService + '</option>');
                    return;
                }

                data.forEach(item => {
                    const id = String(item.itemId ?? item.ItemID ?? item.id ?? '');
                    if (id) {
                        paperItemsById[id] = {
                            itemId: id,
                            itemName: item.itemName ?? item.ItemName ?? item.name ?? '',
                            paperType: item.paperType ?? item.PaperType ?? '',
                            size: item.size ?? item.Size ?? '',
                            color: item.color ?? item.Color ?? '',
                            layer: item.layer ?? item.Layer ?? ''
                        };
                    }
                });

                const options = '<option value="">Select Paper</option>' +
                    data.map(item => {
                        const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                        const name = item.itemName ?? item.ItemName ?? item.name ?? '';
                        return `<option value="${id}">${name}</option>`;
                    }).join('');

                $('#paperItem').html(options);
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading paper items:', error);
                $('#paperItem').html('<option value="">Error loading papers</option>');
            }
        });
    }

    // Load inventory items strictly matching the Lamination category (dynamic sizes & prices from Admin)
    function loadLaminationItems(preferredItemId) {
        laminationItemsById = {};
        updateLaminationPriceDisplay(0);

        $.ajax({
            url: '/Sales/GetLaminationItems',
            type: 'GET',
            cache: false,
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading lamination items:', data.error);
                    $('#laminationItem').html('<option value="">Error: ' + data.error + '</option>');
                    $('#laminationSize').html('<option value="">Select Size</option>');
                    return;
                }

                if (!Array.isArray(data) || data.length === 0) {
                    $('#laminationItem').html('<option value="">No lamination items available</option>');
                    $('#laminationSize').html('<option value="">No sizes configured</option>');
                    return;
                }

                data.forEach(item => {
                    const id = String(item.itemId ?? item.ItemID ?? item.id ?? '');
                    const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                    if (id) {
                        laminationItemsById[id] = {
                            itemId: id,
                            itemName: item.itemName ?? item.ItemName ?? item.name ?? '',
                            size: (item.size ?? item.Size ?? '').trim(),
                            color: item.color ?? item.Color ?? '',
                            unitPrice: price
                        };
                    }
                });

                const itemOptions = '<option value="">Select Lamination Item</option>' +
                    data.map(item => {
                        const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                        const name = item.itemName ?? item.ItemName ?? item.name ?? '';
                        const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                        const priceTag = price > 0 ? ` (₱${price.toFixed(2)})` : '';
                        return `<option value="${id}">${name}${priceTag}</option>`;
                    }).join('');
                $('#laminationItem').html(itemOptions);

                const sizeOptions = '<option value="">Select Size</option>' +
                    data.filter(item => (item.size ?? item.Size ?? '').trim().length > 0)
                        .map(item => {
                            const id = item.itemId ?? item.ItemID ?? item.id ?? '';
                            const size = (item.size ?? item.Size ?? '').trim();
                            const price = parseFloat(item.unitPrice ?? item.UnitPrice ?? 0) || 0;
                            const label = price > 0 ? `${size} — ₱${price.toFixed(2)}` : size;
                            return `<option value="${size}" data-item-id="${id}" data-price="${price.toFixed(2)}">${label}</option>`;
                        }).join('');
                $('#laminationSize').html(sizeOptions);

                if (preferredItemId && laminationItemsById[String(preferredItemId)]) {
                    $('#laminationItem').val(String(preferredItemId)).trigger('change');
                }
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading lamination items:', error);
                $('#laminationItem').html('<option value="">Error loading lamination items</option>');
                $('#laminationSize').html('<option value="">Error loading sizes</option>');
            }
        });
    }

    // Load all Retail Products inventory items from the server
    function loadAllItems() {
        $.ajax({
            url: '/Sales/GetAllItems',
            type: 'GET',
            dataType: 'json',
            success: function (data) {
                if (data && data.error) {
                    console.error('Error loading items:', data.error);
                    showAlert('Error loading items: ' + data.error, 'danger');
                    return;
                }

                if (!Array.isArray(data)) {
                    console.error('Invalid data format received:', data);
                    showAlert('Invalid data format received from server', 'danger');
                    return;
                }

                allItems = data || [];
                currentServiceType = 'Retail';
                displayItems(allItems);
                displayCartItems();
            },
            error: function (xhr, status, error) {
                console.error('AJAX Error loading items:', status, error);
                console.error('Response:', xhr.responseText);
                showAlert('Error loading inventory items: ' + error, 'danger');
            }
        });
    }

    // Setup payment method handlers
    function setupPaymentMethodHandlers() {
        $('input[name="paymentMethod"]').on('change', function () {
            resetPendingSubmissionKey();
            const method = $(this).val();
            if (method === 'Credit') {
                $('#creditFields').slideDown();
            } else {
                $('#creditFields').slideUp();
            }
        });

        $('#clientName, #dueDate').on('change input', function () {
            resetPendingSubmissionKey();
        });
    }

    // Toggle payment method section visibility
    function togglePaymentMethodSection() {
        if (cartItems.length > 0) {
            $('#paymentMethodSection').slideDown();
        } else {
            $('#paymentMethodSection').slideUp();
        }
    }

    // Setup all event handlers
    function setupEventHandlers() {
        // Search functionality
        $('#searchBox').on('keyup', function () {
            if (currentServiceType !== 'Retail') {
                return;
            }

            const searchTerm = $(this).val();

            if (searchTerm.length === 0) {
                displayItems(allItems);
                return;
            }

            $.ajax({
                url: '/Sales/SearchItem',
                type: 'GET',
                data: { term: searchTerm },
                dataType: 'json',
                success: function (data) {
                    if (data.error) {
                        console.error('Search error:', data.error);
                        return;
                    }
                    displayItems(data);
                }
            });
        });

        // Add service to cart button
        $(document).on('click', '.addServiceToCartBtn, #addServiceToCart', function () {
            const serviceType = currentServiceType;

            if (!['Printing', 'Photocopy', 'Lamination', 'Wholesale Printing Service'].includes(serviceType)) {
                alert('Please select a valid service type');
                return;
            }

            if (!servicePricesLoaded) {
                alert('Service prices are still loading. Please try again in a moment.');
                loadServicePrices();
                return;
            }

            let serviceDetails = {};
            let itemName = `${serviceType}`;
            let quantity = 1;

            if (serviceType === 'Lamination') {
                const $selectedSizeOpt = $('#laminationSize option:selected');
                const laminationItemId = $('#laminationItem').val() || String($selectedSizeOpt.attr('data-item-id') || '');
                const selectedItem = laminationItemsById[String(laminationItemId)];
                const laminationItemText = selectedItem ? selectedItem.itemName : $('#laminationItem option:selected').text();
                const laminationSize = $('#laminationSize').val();
                const laminationQuantity = Number($('#laminationQuantity').val());
                const laminationUnitPrice = selectedItem && Number.isFinite(selectedItem.unitPrice) && selectedItem.unitPrice > 0
                    ? selectedItem.unitPrice
                    : parseFloat($selectedSizeOpt.attr('data-price'));

                if (!laminationItemId) {
                    alert('Please select a lamination item');
                    return;
                }

                if (!laminationSize) {
                    alert('Please select a lamination size');
                    return;
                }

                if (!Number.isInteger(laminationQuantity) || laminationQuantity < 1 || laminationQuantity > 10000) {
                    alert('Items must be a whole number from 1 to 10,000');
                    return;
                }

                itemName = `${serviceType} - ${laminationItemText} [${laminationSize}] (${laminationQuantity} items)`;
                quantity = laminationQuantity;
                serviceDetails = {
                    LaminationItemId: laminationItemId,
                    LaminationItemLabel: laminationItemText,
                    Size: laminationSize,
                    Items: laminationQuantity,
                    UnitPrice: Number.isFinite(laminationUnitPrice) && laminationUnitPrice > 0 ? laminationUnitPrice : null
                };
            } else if (serviceType === 'Printing' || serviceType === 'Photocopy') {
                const paperItemValue = $('#paperItem').val();
                const paperItemText = $('#paperItem option:selected').text();
                const paperSize = $('#paperSize').val();
                const printColor = $('#printColor').val();
                const pageCount = Number($('#pageCount').val());
                const copies = Number($('#copies').val());
                const printSide = $('#printSide').val();

                if (!paperItemValue) {
                    alert('Please select a paper type');
                    return;
                }

                if (!Number.isInteger(pageCount) || pageCount < 1 || pageCount > 10000 ||
                    !Number.isInteger(copies) || copies < 1 || copies > 10000) {
                    alert('Pages and copies must be whole numbers from 1 to 10,000');
                    return;
                }

                const paperSheets = calculatePaperSheets(pageCount, copies, printSide);
                itemName = `${serviceType} - ${paperItemText} [${printColor}] (${pageCount} pages x ${copies} copies; ${paperSheets} sheets)`;
                quantity = paperSheets;
                serviceDetails = {
                    PaperType: paperItemValue,
                    PaperTypeLabel: paperItemText,
                    PaperSize: paperSize,
                    PrintColor: printColor,
                    PageCount: pageCount,
                    Copies: copies,
                    PrintSide: printSide,
                    PaperNeeded: paperSheets
                };
            } else if (serviceType === 'Wholesale Printing Service') {
                const wholesaleType = $('#wholesaleType').val();

                if (wholesaleType === 'Bond Paper' || wholesaleType === 'Carbonless Print') {
                    const paperSize = $('#wholesalePaperSize').val();
                    const ply = $('#wholesalePly').val();
                    const plyCount = getPlyMultiplier(ply);
                    const topColor = ($('#wholesaleTopColor').val() || '').trim();
                    const middle1Color = plyCount >= 3 ? ($('#wholesaleMiddle1Color').val() || '').trim() : null;
                    const middle2Color = plyCount >= 4 ? ($('#wholesaleMiddle2Color').val() || '').trim() : null;
                    const middle3Color = plyCount >= 5 ? ($('#wholesaleMiddle3Color').val() || '').trim() : null;
                    const bottomColor = ($('#wholesaleBottomColor').val() || '').trim();
                    const wholesaleQty = Number($('#wholesaleQuantity').val());

                    if (!topColor || !bottomColor ||
                        (plyCount >= 3 && !middle1Color) ||
                        (plyCount >= 4 && !middle2Color) ||
                        (plyCount >= 5 && !middle3Color)) {
                        alert('Please select valid color options (or N/A) for all enabled color fields.');
                        return;
                    }

                    if (!Number.isInteger(wholesaleQty) || wholesaleQty < 1 || wholesaleQty > 10000) {
                        alert('Quantity (Booklets) must be a whole number from 1 to 10,000');
                        return;
                    }

                    const wholesaleOptionKey = buildWholesaleBookletOptionKey(wholesaleType, paperSize, ply, wholesaleQty);
                    const wholesaleUnitPrice = getWholesaleUnitPrice(wholesaleOptionKey);
                    const consumption = calculateWholesaleBookletConsumption(paperSize, wholesaleQty);
                    const activeColors = [topColor, middle1Color, middle2Color, middle3Color, bottomColor]
                        .filter(c => c && c.toUpperCase() !== 'N/A').length;
                    const totalSheets = consumption.sheetsPerColor * Math.max(activeColors, 1);

                    serviceDetails = {
                        WholesaleType: wholesaleType,
                        PaperSize: paperSize,
                        BasePaperSize: consumption.basePaperSize,
                        Ply: ply,
                        TopColor: topColor,
                        Middle1Color: middle1Color,
                        Middle2Color: middle2Color,
                        Middle3Color: middle3Color,
                        BottomColor: bottomColor,
                        WholesaleOptionKey: wholesaleOptionKey,
                        WholesaleUnitPrice: wholesaleUnitPrice,
                        WholesaleQuantity: wholesaleQty,
                        SheetsPerColor: consumption.sheetsPerColor,
                        ReamsPerColor: consumption.reamsPerColor,
                        PaperNeeded: totalSheets
                    };

                    const colorSummary = formatCarbonlessColorSummary(serviceDetails);
                    itemName = `Wholesale Printing (${wholesaleType}) - ${paperSize} (${ply}) [${colorSummary}] (${wholesaleQty} bklt${wholesaleQty === 1 ? '' : 's'})`;
                    quantity = wholesaleQty;
                } else {
                    const formType = ($('#wholesaleNewsprintForm').val() || '').trim();
                    const paperSize = $('#wholesaleNewsprintSize').val();
                    const wholesaleQty = Number($('#wholesaleNewsprintQuantity').val());

                    if (!Number.isInteger(wholesaleQty) || wholesaleQty < 1 || wholesaleQty > 10000) {
                        alert('Quantity (Reams) must be a whole number from 1 to 10,000');
                        return;
                    }

                    const wholesaleOptionKey = `Newsprint - ${paperSize}`;
                    const wholesaleUnitPrice = getWholesaleUnitPrice(wholesaleOptionKey);
                    const label = `Newsprint (${paperSize})`;
                    const formPrefix = formType ? `${formType} - ` : '';

                    itemName = `Wholesale Printing (Newsprint) - ${formPrefix}${label} (${wholesaleQty} ream${wholesaleQty === 1 ? '' : 's'})`;
                    quantity = wholesaleQty;
                    serviceDetails = {
                        WholesaleType: 'Newsprint',
                        FormType: formType || null,
                        PaperType: null,
                        PaperTypeLabel: label,
                        PaperSize: paperSize,
                        WholesaleOptionKey: wholesaleOptionKey,
                        WholesaleUnitPrice: wholesaleUnitPrice,
                        WholesaleQuantity: wholesaleQty
                    };
                }
            }

            const unitPrice = calculateServicePrice(serviceType, quantity, serviceDetails);
            if (!Number.isFinite(unitPrice) || unitPrice <= 0) {
                alert('Unable to calculate a valid service price');
                return;
            }

            const isWholeServicePrice =
                serviceType === 'Printing' ||
                serviceType === 'Photocopy';

            const itemTotal = Math.round(unitPrice * (isWholeServicePrice ? 1 : quantity) * 100) / 100;
            const serviceItem = {
                ItemID: null,
                ItemName: itemName,
                UnitPrice: unitPrice,
                Quantity: quantity,
                Total: itemTotal,
                ServiceType: serviceType,
                ServiceDetails: serviceDetails
            };

            cartItems.push(serviceItem);
            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
            togglePaymentMethodSection();

            // Reset fields
            if (serviceType === 'Lamination') {
                $('#laminationItem').val('');
                $('#laminationSize').val('');
                $('#laminationPriceDisplay').val('₱0.00');
                $('#laminationQuantity').val(1);
            } else if (serviceType === 'Wholesale Printing Service') {
                $('#wholesalePaperSize').val('1/4 Long');
                $('#wholesalePly').val('50X2');
                $('#wholesaleQuantity').val(10);
                $('#wholesaleTopColor').val('White');
                $('#wholesaleMiddle1Color').val('');
                $('#wholesaleMiddle2Color').val('');
                $('#wholesaleMiddle3Color').val('');
                $('#wholesaleBottomColor').val('Yellow');
                updateCarbonlessColorFieldsByPly();
                $('#wholesaleNewsprintForm').val('');
                $('#wholesaleNewsprintItem').val('');
                $('#wholesaleNewsprintQuantity').val(1);
                updateWholesaleDisplays();
            } else {
                $('#paperItem').val('');
                $('#pageCount').val(1);
                $('#copies').val(1);
                updatePaperSheetDisplay();
            }

            alert('Service added to cart!');
        });

        // Cancel before saving: discard cart and return to original Sales Module item listing
        $(document).on('click', '#cancelTransaction', function () {
            if (isSubmittingSale) {
                return;
            }
            cancelTransactionToListing();
        });

        // Save transaction with service support and duplicate submission protection
        $(document).on('click', '#saveTransaction', function () {
            if (isSubmittingSale) {
                return;
            }

            if (cartItems.length === 0) {
                alert('Please add items to cart');
                return;
            }

            const paymentMethod = $('input[name="paymentMethod"]:checked').val() || 'Cash';
            const grandTotal = Math.round(calculateGrandTotal() * 100) / 100;

            if (!['Cash', 'GCash', 'Credit'].includes(paymentMethod)) {
                alert('Please select a valid payment method');
                return;
            }

            if (!Number.isFinite(grandTotal) || grandTotal <= 0) {
                alert('Transaction total must be greater than zero');
                return;
            }

            if (paymentMethod === 'Credit') {
                const clientName = $('#clientName').val().trim();
                const dueDate = $('#dueDate').val();

                if (!clientName) {
                    alert('Please enter client name for credit sales');
                    return;
                }

                if (!dueDate) {
                    alert('Please select a due date for credit sales');
                    return;
                }

                const selectedDate = new Date(dueDate);
                const today = new Date();
                today.setHours(0, 0, 0, 0);

                if (Number.isNaN(selectedDate.getTime()) || selectedDate <= today) {
                    alert('Due date must be in the future');
                    return;
                }
            }

            if (!pendingIdempotencyKey) {
                pendingIdempotencyKey = generateIdempotencyKey();
            }

            const payloadCart = cartItems.map(item => {
                const isWholeServicePrice =
                    item.ServiceType === 'Printing' ||
                    item.ServiceType === 'Photocopy';
                const subTotal = isWholeServicePrice
                    ? Math.round(item.Total * 100) / 100
                    : Math.round(item.Quantity * item.UnitPrice * 100) / 100;
                return {
                    ItemID: item.ItemID || null,
                    Quantity: item.Quantity,
                    UnitPrice: item.UnitPrice,
                    SubTotal: subTotal,
                    ServiceType: item.ServiceType || null,
                    ServiceDetails: item.ServiceDetails ? JSON.stringify(item.ServiceDetails) : null
                };
            });

            const token = $('input[name="__RequestVerificationToken"]').val();

            const saleRequest = {
                IdempotencyKey: pendingIdempotencyKey,
                GrandTotal: grandTotal,
                PaymentMethod: paymentMethod,
                CurrentServiceType: currentServiceType,
                CartItems: payloadCart
            };

            if (paymentMethod === 'Credit') {
                saleRequest.ClientName = $('#clientName').val();
                saleRequest.DueDate = $('#dueDate').val();
            }

            const $saveBtn = $('#saveTransaction');
            isSubmittingSale = true;
            $saveBtn.prop('disabled', true);

            $.ajax({
                url: '/Sales/SaveSale',
                type: 'POST',
                contentType: 'application/json; charset=utf-8',
                headers: {
                    'RequestVerificationToken': token,
                    'Idempotency-Key': pendingIdempotencyKey
                },
                data: JSON.stringify(saleRequest),
                dataType: 'json',
                success: function (response) {
                    if (response.success) {
                        alert(response.message);
                        pendingIdempotencyKey = null;
                        resetSaleForm();
                    } else if (response.duplicate) {
                        alert(response.message);
                        if (response.saleId) {
                            pendingIdempotencyKey = null;
                            resetSaleForm();
                        }
                    } else {
                        pendingIdempotencyKey = null;
                        alert('Error: ' + response.message);
                    }
                },
                error: function (xhr, status, error) {
                    const responseJson = xhr.responseJSON;
                    if (xhr.status === 409 && responseJson && responseJson.duplicate) {
                        alert(responseJson.message || 'This transaction has already been processed.');
                        if (responseJson.saleId) {
                            pendingIdempotencyKey = null;
                            resetSaleForm();
                        }
                        return;
                    }

                    console.error('Save Transaction Error:', error);
                    console.error('Response:', xhr.responseText);
                    alert('Error saving transaction: ' + (responseJson?.message || error));
                },
                complete: function () {
                    isSubmittingSale = false;
                    $saveBtn.prop('disabled', false);
                }
            });
        });

        // Add to cart button for retail items
        $(document).on('click', '.addToCart', function () {
            if (currentServiceType !== 'Retail') {
                alert('Switch to Retail service type to add products');
                return;
            }

            const itemId = $(this).data('id');
            const itemName = $(this).data('name');
            const unitPrice = parseFloat($(this).data('price'));

            const existingItem = cartItems.find(i => i.ItemID === itemId && !i.ServiceType);

            if (existingItem) {
                existingItem.Quantity++;
                existingItem.Total = existingItem.Quantity * unitPrice;
            } else {
                cartItems.push({
                    ItemID: itemId,
                    ItemName: itemName,
                    UnitPrice: unitPrice,
                    Quantity: 1,
                    Total: unitPrice,
                    ServiceType: null
                });
            }

            resetPendingSubmissionKey();
            displayCartItems();
            updateTotalAmount();
            togglePaymentMethodSection();
        });

        // Update quantity for both retail items and services (Printing, Photocopy, Lamination)
        $(document).on('input change', '.itemQuantity', function (event) {
            const index = parseInt($(this).attr('data-index'), 10);
            const item = Number.isInteger(index) ? cartItems[index] : null;
            if (!item) {
                return;
            }

            if (item.ServiceType === 'Printing' ||
                item.ServiceType === 'Photocopy') {
                $(this).val(item.Quantity);
                return;
            }

            const rawVal = $(this).val();
            const newQuantity = Number(rawVal);

            if (!Number.isInteger(newQuantity) || newQuantity < 1 || newQuantity > 10000) {
                if (event.type === 'change') {
                    $(this).val(item.Quantity);
                }
                return;
            }

            item.Quantity = newQuantity;
            item.Total = Math.round(item.UnitPrice * item.Quantity * 100) / 100;

            const $row = $(this).closest('tr');
            if (item.ServiceType === 'Lamination' && item.ServiceDetails) {
                item.ServiceDetails.Items = newQuantity;
                const label = item.ServiceDetails.LaminationItemLabel || item.ServiceDetails.Size || 'Lamination';
                item.ItemName = `${item.ServiceType} - ${label} [${item.ServiceDetails.Size}] (${newQuantity} items)`;
                $row.find('.cart-item-name').text(item.ItemName);
            } else if (item.ServiceType === 'Wholesale Printing Service' && item.ServiceDetails &&
                (item.ServiceDetails.WholesaleType === 'Bond Paper' || item.ServiceDetails.WholesaleType === 'Carbonless Print')) {
                item.ServiceDetails.WholesaleQuantity = newQuantity;
                const optionKey = buildWholesaleBookletOptionKey(item.ServiceDetails.WholesaleType, item.ServiceDetails.PaperSize, item.ServiceDetails.Ply, newQuantity);
                const unitPrice = getWholesaleUnitPrice(optionKey);
                const consumption = calculateWholesaleBookletConsumption(item.ServiceDetails.PaperSize, newQuantity);
                const activeColors = [
                    item.ServiceDetails.TopColor,
                    item.ServiceDetails.Middle1Color,
                    item.ServiceDetails.Middle2Color,
                    item.ServiceDetails.Middle3Color,
                    item.ServiceDetails.BottomColor
                ].filter(c => c && String(c).toUpperCase() !== 'N/A').length;
                item.UnitPrice = unitPrice;
                item.Total = Math.round((unitPrice * newQuantity) * 100) / 100;
                item.ServiceDetails.WholesaleOptionKey = optionKey;
                item.ServiceDetails.WholesaleUnitPrice = unitPrice;
                item.ServiceDetails.BasePaperSize = consumption.basePaperSize;
                item.ServiceDetails.SheetsPerColor = consumption.sheetsPerColor;
                item.ServiceDetails.ReamsPerColor = consumption.reamsPerColor;
                item.ServiceDetails.PaperNeeded = consumption.sheetsPerColor * Math.max(activeColors, 1);
                const colorSummary = formatCarbonlessColorSummary(item.ServiceDetails);
                item.ItemName = `Wholesale Printing (${item.ServiceDetails.WholesaleType}) - ${item.ServiceDetails.PaperSize} (${item.ServiceDetails.Ply}) [${colorSummary}] (${newQuantity} bklt${newQuantity === 1 ? '' : 's'})`;
                $row.find('.cart-item-name').text(item.ItemName);
                $row.find('td').eq(1).text(`₱${unitPrice.toFixed(2)}`);
            } else if (item.ServiceType === 'Wholesale Printing Service' && item.ServiceDetails && item.ServiceDetails.WholesaleType === 'Newsprint') {
                item.ServiceDetails.WholesaleQuantity = newQuantity;
                const label = item.ServiceDetails.PaperTypeLabel || `Newsprint (${item.ServiceDetails.PaperSize})`;
                const formPrefix = item.ServiceDetails.FormType ? `${item.ServiceDetails.FormType} - ` : '';
                item.ItemName = `Wholesale Printing (Newsprint) - ${formPrefix}${label} (${newQuantity} ream${newQuantity === 1 ? '' : 's'})`;
                $row.find('.cart-item-name').text(item.ItemName);
            }

            $row.find('.cart-item-total').text(`₱${item.Total.toFixed(2)}`);
            resetPendingSubmissionKey();
            updateTotalAmount();
        });
    }

    // Calculate service price preview using rates loaded from server database
    function calculateServicePrice(serviceType, quantity, details) {
        let pricePerUnit = 0;

        switch (serviceType) {
            case 'Printing': {
                const printTotalPages = details.PageCount * details.Copies;
                pricePerUnit = servicePrices[`Printing:${details.PrintColor}`] || 0;
                return Math.round(pricePerUnit * printTotalPages * 100) / 100;
            }
            case 'Photocopy': {
                const photocopyTotalPages = details.PageCount * details.Copies;
                pricePerUnit = servicePrices[`Photocopy:${details.PrintColor}`] || 0;
                return Math.round(pricePerUnit * photocopyTotalPages * 100) / 100;
            }
            case 'Lamination': {
                const configuredPrice = details && Number.isFinite(parseFloat(details.UnitPrice)) && parseFloat(details.UnitPrice) > 0
                    ? parseFloat(details.UnitPrice)
                    : (servicePrices['Lamination:Default'] || 0);
                pricePerUnit = configuredPrice;
                return Math.round(pricePerUnit * 100) / 100;
            }
            case 'Wholesale Printing Service': {
                if (!details) {
                    return 0;
                }
                const wholesaleRate = getWholesaleUnitPrice(details.WholesaleOptionKey);
                return Math.round(wholesaleRate * 100) / 100;
            }
            default:
                return 0;
        }
    }

    // Display available items
    function displayItems(items) {
        if (!Array.isArray(items)) {
            console.error('displayItems received non-array:', items);
            $('#retailItemsBody').html('<tr><td colspan="4" class="text-center text-danger">Invalid data received</td></tr>');
            return;
        }

        if (items.length === 0) {
            if (currentServiceType === 'Retail') {
                $('#retailItemsBody').html('<tr><td colspan="4" class="text-center">No items found</td></tr>');
            } else {
                $('#retailItemsBody').html('');
            }
            return;
        }

        const html = items.map(item => {
            const id = item.ItemID ?? item.itemId ?? item.itemID ?? item.id ?? '';
            const name = item.ItemName ?? item.itemName ?? item.name ?? '';
            const unitPrice = parseFloat(item.UnitPrice ?? item.unitPrice ?? item.price ?? 0) || 0;
            const qty = item.Quantity ?? item.quantity ?? item.qty ?? 0;

            return `
                <tr>
                    <td>${name}</td>
                    <td>₱${unitPrice.toFixed(2)}</td>
                    <td>${qty}</td>
                    <td>
                        <button type="button" class="btn btn-sm btn-primary addToCart" 
                                data-id="${id}" 
                                data-name="${name}" 
                                data-price="${unitPrice}">
                            Add to Cart
                        </button>
                    </td>
                </tr>
            `;
        }).join('');

        $('#retailItemsBody').html(html);
    }

    // Display items in cart
    function displayCartItems() {
        if (cartItems.length === 0) {
            $('#cartTotalFooter').hide();
            $('#salesBody').html('<tr><td colspan="5" class="text-center">No items in cart</td></tr>');
            return;
        }

        const html = cartItems.map((item, index) => `
            <tr>
                <td class="cart-item-name">${item.ItemName}</td>
                <td>₱${parseFloat(item.UnitPrice).toFixed(2)}</td>
                <td>
                    <input type="number" class="form-control itemQuantity" 
                           style="width: 80px;" 
                           value="${item.Quantity}" 
                           min="1"
                           max="${item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy' ? '100000000' : '10000'}"
                           ${item.ServiceType === 'Printing' || item.ServiceType === 'Photocopy' ? 'readonly' : ''}
                           data-index="${index}"
                           data-id="${item.ItemID || 'service-' + index}">
                </td>
                <td class="cart-item-total">₱${parseFloat(item.Total).toFixed(2)}</td>
                <td>
                    <button type="button" class="btn btn-sm btn-danger removeFromCart"
                            data-id="${item.ItemID || 'service-' + index}"
                            data-index="${index}">
                        Remove
                    </button>
                </td>
            </tr>
        `).join('');

        $('#salesBody').html(html);
        $('#cartTotalFooter').show();
    }

    // Update total amount display
    function updateTotalAmount() {
        const total = cartItems.reduce((sum, item) => sum + (item.Total || 0), 0);
        $('#totalAmount').text(total.toFixed(2));
        if (cartItems.length > 0) {
            $('#cartTotalFooter').show();
        } else {
            $('#cartTotalFooter').hide();
        }
    }

    // Calculate grand total
    function calculateGrandTotal() {
        return cartItems.reduce((sum, item) => sum + (item.Total || 0), 0);
    }

    $(document).on('click.salesCart', '.removeFromCart', function (event) {
        event.preventDefault();

        const itemIndex = $(this).closest('tr').index();
        const item = cartItems[itemIndex];

        if (item && item.ItemID == null) {
            cartItems.splice(itemIndex, 1);
        } else {
            const itemId = $(this).data('id');
            cartItems = cartItems.filter(i => i.ItemID !== itemId);
        }

        resetPendingSubmissionKey();
        displayCartItems();
        updateTotalAmount();
        togglePaymentMethodSection();
    });

    // Helper function for alerts
    function showAlert(message, type = 'info') {
        alert(message);
    }

    // Public API
    return {
        init: initializeSales
    };
})();
