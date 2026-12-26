const toggler = document.querySelector(".sidebar-toggle");
const sidebar = document.querySelector("#sidebar");
const main = document.querySelector(".main");

if (toggler && sidebar && main) {
    toggler.addEventListener("click", function () {
        sidebar.classList.toggle("expanded");
        main.classList.toggle("expanded");
    });
}

// Main application initialization
$(document).ready(function () {
    // Initialize modules based on page context
    if ($('#salesBody').length > 0) {
        if (typeof SalesModule !== 'undefined') {
            SalesModule.init();
        } else {
            console.error('SalesModule not loaded');
        }
    }

    // Initialize PDF export modules
    if ($('#exportPdfBtn').length > 0) {
        if (typeof PdfExportModule !== 'undefined') {
            PdfExportModule.initAdmin();
        }
    }
    if ($('#staffExportPdfBtn').length > 0) {
        if (typeof PdfExportModule !== 'undefined') {
            PdfExportModule.initStaff();
        }
    }

    // Initialize credit collections
    if (typeof CreditCollectionsModule !== 'undefined') {
        CreditCollectionsModule.init();
    }
});