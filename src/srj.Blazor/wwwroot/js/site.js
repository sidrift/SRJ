window.closeNavMenu = function () {
    const menu = document.getElementById("menu-toggle");

    if (menu) {
        menu.checked = false;
    }
};

window.registerOutsideClick = (profileMenu) => {

    if (!profileMenu) {
        return;
    }

    document.addEventListener("click", function (event) {
        if (!profileMenu) {
            return;
        }
        const clickedInside =
            profileMenu.contains(event.target);
        if (!clickedInside && profileMenu.open) {
            profileMenu.removeAttribute("open");
        }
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