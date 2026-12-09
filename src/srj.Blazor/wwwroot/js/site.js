window.closeNavMenu = function () {
    const menu = document.getElementById("menu-toggle");

    if (menu) {
        menu.checked = false;
    }
};

window.registerOutsideClick = (profileMenu) => {

    if (!profileMenu) return;

    // Remove previous listener if already registered.
    if (profileMenu._outsideClickHandler) {
        document.removeEventListener(
            "pointerdown",
            profileMenu._outsideClickHandler,
            true
        );
    }

    profileMenu._outsideClickHandler = (event) => {

        // Close dropdown when tapping anywhere outside it.
        if (!profileMenu.contains(event.target)) {
            profileMenu.removeAttribute("open");
        }

    };

    // Works with mouse, touchscreen and mobile Safari.
    document.addEventListener(
        "pointerdown",
        profileMenu._outsideClickHandler,
        true
    );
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

window.scrollToTop = () => {
    window.scrollTo({
        top: 0,
        behavior: "smooth"
    });
};