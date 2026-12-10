document.addEventListener("DOMContentLoaded", function () {

    // ------------------------------------------------------------
    // ELEMENTS
    // ------------------------------------------------------------
    const jobList = document.getElementById("jobList");

    const keywordSearch = document.getElementById("keywordSearch");
    const locationSearch = document.getElementById("locationSearch");
    const searchButton = document.getElementById("searchButton");

    const categoryFilter = document.getElementById("categoryFilter");
    const minSalary = document.getElementById("minSalary");
    const maxSalary = document.getElementById("maxSalary");

    const applyFilters = document.getElementById("applyFilters");
    const clearFilters = document.getElementById("clearFilters");
    const sortJobs = document.getElementById("sortJobs");

    const filterSidebar = document.getElementById("filterSidebar");
    const openFilters = document.getElementById("openFilters");
    const closeFilters = document.getElementById("closeFilters");

    const jobDetailPanel = document.getElementById("jobDetailPanel");
    const detailPlaceholder = document.getElementById("detailPlaceholder");
    const detailContent = document.getElementById("detailContent");

    const mobileDetailOverlay = document.getElementById("mobileDetailOverlay");
    const mobileDetailContent = document.getElementById("mobileDetailContent");
    const closeJobDetails = document.getElementById("closeJobDetails");

    // URL used to load one job, e.g. /Home/JobDetails  (set in the .cshtml)
    const detailsUrl = jobList ? jobList.dataset.detailsUrl : "";

    // Details already loaded once (so a second click is instant)
    const detailsCache = new Map();

    // Used to ignore slow answers when the user clicks another job quickly
    let latestRequestedId = null;

    // ------------------------------------------------------------
    // HELPERS
    // ------------------------------------------------------------
    function isMobileLayout() {
        return window.matchMedia("(max-width: 1250px)").matches;
    }

    function closeMobileDetails() {
        if (mobileDetailOverlay) mobileDetailOverlay.classList.remove("open");
        document.body.style.overflow = "";
    }

    function getChecked(filterName) {
        return Array.from(
            document.querySelectorAll('.job-filter[data-filter="' + filterName + '"]:checked')
        ).map(function (input) { return input.value; });
    }

    // ------------------------------------------------------------
    // FILTERS / SEARCH / SORT  ->  reload the page with ?query
    // The SERVER does the filtering, sorting and paging.
    // ------------------------------------------------------------
    function goToResults() {
        const params = new URLSearchParams();

        function add(key, value) {
            if (value !== undefined && value !== null && String(value).trim() !== "") {
                params.append(key, String(value).trim());
            }
        }

        add("keyword", keywordSearch ? keywordSearch.value : "");
        add("location", locationSearch ? locationSearch.value : "");
        add("category", categoryFilter ? categoryFilter.value : "");
        add("minSalary", minSalary ? minSalary.value : "");
        add("maxSalary", maxSalary ? maxSalary.value : "");

        if (sortJobs && sortJobs.value !== "recent") {
            add("sort", sortJobs.value);
        }

        getChecked("employment").forEach(function (v) { add("employment", v); });
        getChecked("workplace").forEach(function (v) { add("workplace", v); });

        // No "page" value = page 1
        const query = params.toString();
        window.location.href = window.location.pathname + (query ? "?" + query : "");
    }

    if (searchButton) searchButton.addEventListener("click", goToResults);
    if (applyFilters) applyFilters.addEventListener("click", goToResults);
    if (sortJobs) sortJobs.addEventListener("change", goToResults);

    // Press Enter inside the search boxes
    [keywordSearch, locationSearch, categoryFilter, minSalary, maxSalary].forEach(function (input) {
        if (!input) return;
        input.addEventListener("keydown", function (event) {
            if (event.key === "Enter") {
                event.preventDefault();
                goToResults();
            }
        });
    });

    // Clear all = open the page with no filters
    if (clearFilters) {
        clearFilters.addEventListener("click", function () {
            window.location.href = window.location.pathname;
        });
    }

    // ------------------------------------------------------------
    // OPEN JOB DETAILS (loads ONE job from the server when clicked)
    // ------------------------------------------------------------
    function showDetails(html) {
        if (isMobileLayout()) {
            mobileDetailContent.innerHTML = html;
            mobileDetailOverlay.classList.add("open");
            document.body.style.overflow = "hidden";
        } else {
            detailContent.innerHTML = html;
            if (detailPlaceholder) detailPlaceholder.style.display = "none";
            jobDetailPanel.scrollTop = 0;
        }
    }

    function showLoading() {
        const html = '<div class="detail-loading">Loading job details…</div>';
        if (isMobileLayout()) {
            mobileDetailContent.innerHTML = html;
            mobileDetailOverlay.classList.add("open");
            document.body.style.overflow = "hidden";
        } else {
            detailContent.innerHTML = html;
            if (detailPlaceholder) detailPlaceholder.style.display = "none";
        }
    }

    function showError() {
        showDetails('<div class="detail-loading">Could not load this job. Please try again.</div>');
    }

    async function openJobDetails(card) {
        if (!card) return;

        const id = card.dataset.id;
        if (!id || !detailsUrl) return;

        // Highlight the selected card
        jobList.querySelectorAll(".job-item.selected").forEach(function (item) {
            item.classList.remove("selected");
        });
        card.classList.add("selected");

        latestRequestedId = id;

        // Already loaded before? Show it immediately.
        if (detailsCache.has(id)) {
            showDetails(detailsCache.get(id));
            return;
        }

        showLoading();

        try {
            const response = await fetch(detailsUrl + "/" + encodeURIComponent(id), {
                headers: { "X-Requested-With": "XMLHttpRequest" },
                credentials: "same-origin"
            });

            if (!response.ok) throw new Error("HTTP " + response.status);

            const html = await response.text();
            detailsCache.set(id, html);

            // Show it only if the user did not click another job meanwhile
            if (latestRequestedId === id) {
                showDetails(html);
            }
        } catch (error) {
            if (latestRequestedId === id) showError();
        }
    }

    // One click handler for all job cards
    if (jobList) {
        jobList.addEventListener("click", function (event) {
            const card = event.target.closest(".job-item");
            if (!card) return;

            // Let links inside the card work normally
            if (event.target.closest("a")) return;

            openJobDetails(card);
        });
    }

    if (closeJobDetails) {
        closeJobDetails.addEventListener("click", closeMobileDetails);
    }

    // ------------------------------------------------------------
    // MOBILE FILTER OPEN / CLOSE
    // ------------------------------------------------------------
    if (openFilters) {
        openFilters.addEventListener("click", function () {
            filterSidebar.classList.add("open");
        });
    }

    if (closeFilters) {
        closeFilters.addEventListener("click", function () {
            filterSidebar.classList.remove("open");
        });
    }

    window.addEventListener("resize", function () {
        if (!isMobileLayout()) closeMobileDetails();
    });

    // ------------------------------------------------------------
    // ON PAGE LOAD: on desktop, show the first job in the right panel
    // ------------------------------------------------------------
    if (jobList && !isMobileLayout()) {
        const firstCard = jobList.querySelector(".job-item");
        if (firstCard) openJobDetails(firstCard);
    }
});
