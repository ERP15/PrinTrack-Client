(function () {
    const timeoutMs = 1200 * 1000;
    const warningMs = 1140 * 1000;
    const activityBroadcastKey = 'printtrack-session-activity';
    const logoutBroadcastKey = 'printtrack-session-expired';
    const heartbeatIntervalMs = 30000;
    let lastActivityAt = Date.now();
    let lastHeartbeatAt = 0;
    let lastBroadcastAt = 0;
    let warningElement = null;
    let warningTimer = null;
    let logoutTimer = null;

    const channel = 'BroadcastChannel' in window
        ? new BroadcastChannel('printtrack-session')
        : null;

    function getToken() {
        return document.querySelector('input[name="__RequestVerificationToken"]')?.value || '';
    }

    function broadcast(key, value) {
        localStorage.setItem(key, value);
        channel?.postMessage({ key: key, value: value });
    }

    function markActivity(shareActivity) {
        lastActivityAt = Date.now();
        scheduleTimers();

        if (shareActivity && Date.now() - lastBroadcastAt >= 1000) {
            lastBroadcastAt = Date.now();
            broadcast(activityBroadcastKey, String(lastActivityAt));
        }

        if (Date.now() - lastHeartbeatAt >= heartbeatIntervalMs) {
            lastHeartbeatAt = Date.now();
            fetch('/Login/Activity', {
                method: 'POST',
                credentials: 'same-origin',
                headers: {
                    'Content-Type': 'application/x-www-form-urlencoded; charset=UTF-8',
                    'Accept': 'application/json'
                },
                body: '__RequestVerificationToken=' + encodeURIComponent(getToken())
            }).then(function (response) {
                if (response.status === 401) {
                    expireSession();
                }
            }).catch(function () {
                // A later activity retries the heartbeat; no authentication data is logged.
            });
        }
    }

    function createWarning() {
        if (warningElement) {
            return;
        }

        warningElement = document.createElement('div');
        warningElement.setAttribute('role', 'alertdialog');
        warningElement.style.cssText = 'position:fixed;inset:0;background:rgba(0,0,0,.45);display:flex;align-items:center;justify-content:center;z-index:2000;';
        warningElement.innerHTML = '<div style="background:#fff;border-radius:8px;max-width:420px;padding:24px;text-align:center;box-shadow:0 8px 30px rgba(0,0,0,.25);font-family:Arial,sans-serif;">' +
            '<h5 style="margin:0 0 12px;">Session Expiring</h5>' +
            '<p style="margin:0 0 20px;">You will be automatically logged out in 1 minute due to inactivity.</p>' +
            '<button type="button" id="stayLoggedInButton" class="btn btn-primary">Stay Logged In</button>' +
            '</div>';
        document.body.appendChild(warningElement);
        document.getElementById('stayLoggedInButton').addEventListener('click', function () {
            warningElement.remove();
            warningElement = null;
            markActivity(true);
        });
    }

    function expireSession() {
        if (logoutTimer) {
            clearTimeout(logoutTimer);
        }
        broadcast(logoutBroadcastKey, String(Date.now()));
        window.location.replace('/Login/Login?expired=true');
    }

    function scheduleTimers() {
        clearTimeout(warningTimer);
        clearTimeout(logoutTimer);

        warningTimer = setTimeout(function () {
            if (Date.now() - lastActivityAt >= warningMs) {
                createWarning();
            }
        }, Math.max(0, warningMs - (Date.now() - lastActivityAt)));

        logoutTimer = setTimeout(function () {
            if (Date.now() - lastActivityAt >= timeoutMs) {
                expireSession();
            } else {
                scheduleTimers();
            }
        }, Math.max(0, timeoutMs - (Date.now() - lastActivityAt)));
    }

    function handleSharedActivity(value) {
        const activityAt = Number(value);
        if (Number.isFinite(activityAt) && activityAt > lastActivityAt) {
            lastActivityAt = activityAt;
            scheduleTimers();
        }
    }

    ['mousemove', 'mousedown', 'keydown', 'scroll', 'touchstart'].forEach(function (eventName) {
        document.addEventListener(eventName, function () {
            markActivity(true);
        }, { passive: true });
    });

    window.addEventListener('storage', function (event) {
        if (event.key === activityBroadcastKey) {
            handleSharedActivity(event.newValue);
        } else if (event.key === logoutBroadcastKey) {
            window.location.replace('/Login/Login?expired=true');
        }
    });

    channel?.addEventListener('message', function (event) {
        if (event.data?.key === activityBroadcastKey) {
            handleSharedActivity(event.data.value);
        } else if (event.data?.key === logoutBroadcastKey) {
            window.location.replace('/Login/Login?expired=true');
        }
    });

    window.addEventListener('pageshow', function () {
        markActivity(false);
    });

    document.querySelector('form[action*="/Login/Logout"]')?.addEventListener('submit', function () {
        broadcast(logoutBroadcastKey, String(Date.now()));
    });

    scheduleTimers();
})();
