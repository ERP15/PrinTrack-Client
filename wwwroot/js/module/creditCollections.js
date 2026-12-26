// Credit Collections - Update Payment Status
const CreditCollectionsModule = (function () {
    function initialize() {
        $(document).on('click', '.updateStatus', function (e) {
            e.preventDefault();

            const $button = $(this);
            const saleId = $button.data('sale-id');
            const newStatus = $button.data('status');
            const rawBalance = parseFloat($button.attr('data-balance'));
            const hasBalance = Number.isFinite(rawBalance) && rawBalance > 0;
            const originalHtml = $button.html();

            if (!saleId || !newStatus) {
                alert('Invalid sale ID or status');
                return;
            }

            let paymentAmount = null;
            if (newStatus === 'Partial') {
                const minPartialPayment = hasBalance
                    ? Math.min(rawBalance, Math.max(0.01, Math.round(rawBalance * 0.20 * 100) / 100))
                    : 0;
                const balanceHint = hasBalance
                    ? ` (Remaining balance: ₱${rawBalance.toFixed(2)}, Minimum 20%: ₱${minPartialPayment.toFixed(2)})`
                    : '';
                const input = prompt(`Enter partial payment amount${balanceHint}:`);
                if (input === null) {
                    return;
                }

                paymentAmount = parseFloat(input.trim());
                if (!Number.isFinite(paymentAmount) || paymentAmount <= 0) {
                    alert('Please enter a valid payment amount greater than 0.');
                    return;
                }

                if (hasBalance && Math.round(paymentAmount * 100) < Math.round(minPartialPayment * 100)) {
                    alert(`Partial payment must be at least 20% of the remaining balance (minimum ₱${minPartialPayment.toFixed(2)}).`);
                    return;
                }

                if (hasBalance && Math.round(paymentAmount * 100) > Math.round(rawBalance * 100)) {
                    alert(`Payment amount cannot exceed the remaining balance of ₱${rawBalance.toFixed(2)}.`);
                    return;
                }
            } else {
                const confirmMsg = hasBalance
                    ? `Are you sure you want to mark Sale #${saleId} as Paid (collect remaining balance of ₱${rawBalance.toFixed(2)})?`
                    : `Are you sure you want to mark this sale as ${newStatus}?`;
                if (!confirm(confirmMsg)) {
                    return;
                }
            }

            const token = $('input[name="__RequestVerificationToken"]').val();
            const postData = {
                __RequestVerificationToken: token,
                SaleID: saleId,
                status: newStatus
            };

            if (paymentAmount !== null) {
                postData.amount = paymentAmount;
            }

            $button.prop('disabled', true).html('<i class="fa-solid fa-spinner fa-spin"></i> Updating...');

            $.ajax({
                url: '/Admin/UpdateCreditCollectionStatus',
                type: 'POST',
                dataType: 'json',
                data: postData,
                headers: {
                    'RequestVerificationToken': token
                },
                success: function (response) {
                    if (response.success) {
                        if (response.formattedTotalCreditSales !== undefined) {
                            $('#creditCollectionsTotalCreditSales').text('₱' + response.formattedTotalCreditSales);
                            $('#adminTotalCreditSales').text('₱' + response.formattedTotalCreditSales);
                        }
                        try {
                            localStorage.setItem('printtrack_credit_updated', Date.now().toString());
                        } catch (err) {
                            // Ignore storage errors
                        }
                        alert(response.message);
                        const targetTab = (newStatus === 'Partial' && (!hasBalance || Math.round(paymentAmount * 100) < Math.round(rawBalance * 100)))
                            ? 'partial'
                            : 'paid';
                        window.location.href = `/Admin/CreditCollections?tab=${targetTab}`;
                    } else {
                        alert('Error: ' + response.message);
                        $button.prop('disabled', false).html(originalHtml);
                    }
                },
                error: function (xhr, status, error) {
                    console.error('AJAX Error:', error);
                    const message = xhr.responseJSON?.message || 'An error occurred while updating the status.';
                    alert(message);
                    $button.prop('disabled', false).html(originalHtml);
                }
            });
        });
    }

    // Public API
    return {
        init: initialize
    };
})();
