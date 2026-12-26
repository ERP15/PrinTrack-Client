// PDF export functionality for reports
const PdfExportModule = (function () {
    function initializeAdminExport() {
        const exportPdfBtn = document.getElementById("exportPdfBtn");
        if (exportPdfBtn) {
            exportPdfBtn.addEventListener("click", function (e) {
                e.preventDefault();
                
                // Get form element to ensure we're reading current values
                const form = document.getElementById("filterForm");
                if (!form) {
                    console.error("Filter form not found");
                    return;
                }

                if (form._dateFilterValidator && !form._dateFilterValidator.validate({ forExport: true })) {
                    return;
                }

                const startInput = document.getElementById("startDate");
                const endInput = document.getElementById("endDate");
                const paymentMethodSelect = document.getElementById("paymentMethod");

                const startDate = startInput?.value || '';
                const endDate = endInput?.value || '';
                const paymentMethod = paymentMethodSelect?.value || '';

                //// ✅ DEBUG: Log the exact values from form
                //console.log('PDF Export - Form Values:', {
                //    startDate,
                //    endDate,
                //    paymentMethod,
                //    formElement: form
                //});

                // Build URL using URLSearchParams for proper encoding
                const params = new URLSearchParams();
                if (startDate) params.append('startDate', startDate);
                if (endDate) params.append('endDate', endDate);
                params.append('paymentMethod', paymentMethod); // Always include, even if empty

                const url = `/Admin/SalesReportPDF?${params.toString()}`;
                
                console.log('Final PDF URL:', url);
                window.location.href = url;
            });
        }
    }

    function initializeStaffExport() {
        const staffExportPdfBtn = document.getElementById("staffExportPdfBtn");
        if (staffExportPdfBtn) {
            staffExportPdfBtn.addEventListener("click", function (e) {
                e.preventDefault();


                const form = document.getElementById("filterForm");
                if (!form) {
                    console.error("Filter form not found");
                    return;
                }

                if (form._dateFilterValidator && !form._dateFilterValidator.validate({ forExport: true })) {
                    return;
                }


                const startInput = document.getElementById("startDate");
                const endInput = document.getElementById("endDate");
                const paymentMethodSelect = document.getElementById("paymentMethod");

                const startDate = startInput?.value || '';
                const endDate = endInput?.value || '';
                const paymentMethod = paymentMethodSelect?.value || '';

                const params = new URLSearchParams();
                if (startDate) params.append('startDate', startDate);
                if (endDate) params.append('endDate', endDate);
                params.append('paymentMethod', paymentMethod); 

                const url = `/Staff/StaffSalesReportPDF?${params.toString()}`;
                
                window.location.href = url;
            });
        }
    }

    // Public API
    return {
        initAdmin: initializeAdminExport,
        initStaff: initializeStaffExport
    };
})();