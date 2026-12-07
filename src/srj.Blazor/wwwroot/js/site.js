window.closeNavMenu = function () {
    const menu = document.getElementById("menu-toggle");

    if (menu) {
        menu.checked = false;
    }
};

window.registerOutsideClick = function (profileMenu) {
    if (!profileMenu || profileMenu.dataset.outsideClickRegistered === "true") {
        return;
    }

    profileMenu.dataset.outsideClickRegistered = "true";

    document.addEventListener("click", function (event) {
        // Keep dropdown open when clicking inside it.
        if (profileMenu.contains(event.target)) {
            return;
        }

        // Close dropdown when clicking anywhere outside.
        profileMenu.removeAttribute("open");
    });
};

window.registerSidebarOutsideClick = function (dotnetRef) {
    document.addEventListener("click", function (event) {
        const sidebar = document.querySelector(".sidebar");
        const hamburger = event.target.closest(".navbar-toggler");
        const menuToggle = document.getElementById("menu-toggle");

        // Do not close the menu when clicking the hamburger.
        if (hamburger) {
            return;
        }

        // Close only when clicking outside the sidebar.
        if (sidebar &&
            !sidebar.contains(event.target) &&
            menuToggle &&
            menuToggle.checked) {

            menuToggle.checked = false;
            dotnetRef.invokeMethodAsync("CloseMenu");
        }
    });
};


window.toggleNavMenu = function () {
    const menuToggle = document.getElementById("menu-toggle");

    if (menuToggle) {
        menuToggle.checked = !menuToggle.checked;
    }
};