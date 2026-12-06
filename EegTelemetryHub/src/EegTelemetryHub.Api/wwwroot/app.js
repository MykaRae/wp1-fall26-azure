const pollIntervalMs = 5000;
const connectionState = { connected: 0, disconnected: 1 };
const statusNames = ["Normal", "Warning", "Critical"];
const severityNames = ["Warning", "Critical"];

const elements = {
    apiStatus: document.querySelector("#api-status"),
    message: document.querySelector("#message"),
    deviceForm: document.querySelector("#device-form"),
    displayName: document.querySelector("#display-name"),
    channelCount: document.querySelector("#channel-count"),
    sampleRate: document.querySelector("#sample-rate"),
    deviceEnabled: document.querySelector("#device-enabled"),
    saveDevice: document.querySelector("#save-device"),
    cancelEdit: document.querySelector("#cancel-edit"),
    deviceSelect: document.querySelector("#device-select"),
    editDevice: document.querySelector("#edit-device"),
    deleteDevice: document.querySelector("#delete-device"),
    startStream: document.querySelector("#start-stream"),
    stopStream: document.querySelector("#stop-stream"),
    refresh: document.querySelector("#refresh"),
    overallStatus: document.querySelector("#overall-status"),
    lastUpdated: document.querySelector("#last-updated"),
    signalQuality: document.querySelector("#signal-quality"),
    activeChannels: document.querySelector("#active-channels"),
    actualSampleRate: document.querySelector("#actual-sample-rate"),
    droppedPackets: document.querySelector("#dropped-packets"),
    connectionState: document.querySelector("#connection-state"),
    alertList: document.querySelector("#alert-list"),
    readingsBody: document.querySelector("#readings-body")
};

let devices = [];
let selectedDeviceId = "";
let editingDeviceId = "";
let isStreaming = false;
let isPolling = false;
let pollTimer;
let streamSequence = 0;
let selectionVersion = 0;

async function requestJson(path, options = {}) {
    let response;
    try {
        response = await fetch(path, {
            ...options,
            headers: {
                Accept: "application/json",
                ...(options.body ? { "Content-Type": "application/json" } : {}),
                ...options.headers
            }
        });
    } catch {
        throw new Error("Could not reach the API. Check the server and your network connection.");
    }

    const responseText = await response.text();
    let payload = null;
    if (responseText) {
        try {
            payload = JSON.parse(responseText);
        } catch {
            if (response.ok) {
                throw new Error("The API returned an unreadable response.");
            }
        }
    }

    if (!response.ok) {
        throw new Error(payload?.error?.message || `The API request failed (HTTP ${response.status}).`);
    }

    return payload;
}

function showMessage(message, kind = "success") {
    elements.message.textContent = message;
    elements.message.dataset.kind = kind;
    elements.message.setAttribute("role", kind === "error" ? "alert" : "status");
    elements.message.hidden = false;
}

function clearMessage() {
    elements.message.textContent = "";
    elements.message.hidden = true;
}

async function checkApi() {
    try {
        const response = await fetch("/health", { headers: { Accept: "application/json" } });
        if (!response.ok) {
            throw new Error(`Health check failed with HTTP ${response.status}.`);
        }

        elements.apiStatus.textContent = "API connected";
        elements.apiStatus.dataset.state = "ok";
    } catch {
        elements.apiStatus.textContent = "API unavailable";
        elements.apiStatus.dataset.state = "error";
    }
}

function selectedDevice() {
    return devices.find(device => device.deviceId === selectedDeviceId) || null;
}

function updateControls() {
    const device = selectedDevice();
    const hasDevice = device !== null;

    elements.deviceSelect.disabled = devices.length === 0;
    elements.editDevice.disabled = !hasDevice;
    elements.deleteDevice.disabled = !hasDevice;
    elements.startStream.disabled = !hasDevice || !device.isEnabled || isStreaming;
    elements.stopStream.disabled = !isStreaming;
    elements.refresh.disabled = !hasDevice;
}

async function loadDevices(preferredDeviceId = selectedDeviceId) {
    const previousSelection = selectedDeviceId;
    devices = await requestJson("/api/devices");
    const preferredSelection = preferredDeviceId;
    selectedDeviceId = devices.some(device => device.deviceId === preferredSelection)
        ? preferredSelection
        : devices[0]?.deviceId || "";
    if (selectedDeviceId !== previousSelection) {
        selectionVersion += 1;
    }

    elements.deviceSelect.replaceChildren();
    if (devices.length === 0) {
        const option = document.createElement("option");
        option.value = "";
        option.textContent = "No devices yet";
        elements.deviceSelect.append(option);
    } else {
        for (const device of devices) {
            const option = document.createElement("option");
            option.value = device.deviceId;
            option.textContent = device.displayName;
            elements.deviceSelect.append(option);
        }
        elements.deviceSelect.value = selectedDeviceId;
    }

    updateControls();
    if (!selectedDeviceId) {
        renderEmptyDashboard("Create or select a device to view telemetry.");
    }
}

function resetDeviceForm() {
    editingDeviceId = "";
    elements.deviceForm.reset();
    elements.channelCount.value = "8";
    elements.sampleRate.value = "256";
    elements.deviceEnabled.checked = true;
    elements.saveDevice.textContent = "Add device";
    elements.cancelEdit.hidden = true;
}

function beginEdit() {
    const device = selectedDevice();
    if (!device) {
        return;
    }

    editingDeviceId = device.deviceId;
    elements.displayName.value = device.displayName;
    elements.channelCount.value = String(device.configuredChannelCount);
    elements.sampleRate.value = String(device.expectedSampleRateHz);
    elements.deviceEnabled.checked = device.isEnabled;
    elements.saveDevice.textContent = "Save changes";
    elements.cancelEdit.hidden = false;
    elements.displayName.focus();
}

async function saveDevice(event) {
    event.preventDefault();
    clearMessage();

    const request = {
        displayName: elements.displayName.value.trim(),
        configuredChannelCount: Number(elements.channelCount.value),
        expectedSampleRateHz: Number(elements.sampleRate.value),
        isEnabled: elements.deviceEnabled.checked
    };

    try {
        const wasEditing = Boolean(editingDeviceId);
        const path = wasEditing ? `/api/devices/${editingDeviceId}` : "/api/devices";
        const method = wasEditing ? "PUT" : "POST";
        const savedDevice = await requestJson(path, {
            method,
            body: JSON.stringify(request)
        });

        isStreaming = false;
        resetDeviceForm();
        await loadDevices(savedDevice.deviceId);
        updateControls();
        showMessage(wasEditing ? "Device profile updated." : "Device profile created.");
        void pollDashboard();
    } catch (error) {
        showMessage(error.message, "error");
    }
}

async function deleteDevice() {
    const device = selectedDevice();
    if (!device || !window.confirm(`Delete the profile "${device.displayName}"? Stored telemetry is retained.`)) {
        return;
    }

    try {
        await requestJson(`/api/devices/${device.deviceId}`, { method: "DELETE" });
        isStreaming = false;
        resetDeviceForm();
        await loadDevices("");
        updateControls();
        showMessage("Device profile deleted. Its stored telemetry is retained.");
    } catch (error) {
        showMessage(error.message, "error");
    }
}

function mockReading(device) {
    streamSequence += 1;
    const quality = streamSequence % 8 === 0
        ? 45
        : streamSequence % 3 === 0
            ? 72
            : 92;
    const droppedPackets = streamSequence % 6 === 0
        ? 20
        : streamSequence % 3 === 0
            ? 5
            : 0;
    const activeChannelCount = streamSequence % 5 === 0
        ? Math.max(0, device.configuredChannelCount - 1)
        : device.configuredChannelCount;

    return {
        observedAtUtc: new Date().toISOString(),
        activeChannelCount,
        sampleRateHz: device.expectedSampleRateHz,
        signalQualityPercent: quality,
        droppedPacketCount: droppedPackets,
        connectionState: connectionState.connected
    };
}

async function sendMockReading(device) {
    await requestJson(`/api/devices/${device.deviceId}/telemetry`, {
        method: "POST",
        body: JSON.stringify(mockReading(device))
    });
}

async function pollDashboard() {
    if (isPolling || !selectedDeviceId) {
        return;
    }

    isPolling = true;
    const deviceId = selectedDeviceId;
    const version = selectionVersion;
    const device = selectedDevice();

    try {
        if (isStreaming && device?.isEnabled) {
            await sendMockReading(device);
        }

        const [status, readings] = await Promise.all([
            requestJson(`/api/devices/${deviceId}/status`),
            requestJson(`/api/devices/${deviceId}/telemetry?limit=20`)
        ]);

        if (version === selectionVersion && deviceId === selectedDeviceId) {
            renderDashboard(status, readings);
        }
    } catch (error) {
        if (isStreaming) {
            isStreaming = false;
            updateControls();
            showMessage(`Mock stream stopped: ${error.message}`, "error");
        } else {
            showMessage(error.message, "error");
        }
    } finally {
        isPolling = false;
    }
}

function renderDashboard(status, readings) {
    const reading = status.latestReading;
    if (!reading) {
        renderEmptyDashboard("No recent telemetry. Start the mock stream to create readings.");
        return;
    }

    const assessment = status.assessment;
    const statusName = assessment ? statusNames[assessment.status] || "Unknown" : "Unknown";
    elements.overallStatus.textContent = statusName;
    elements.overallStatus.dataset.status = statusName.toLowerCase();
    elements.lastUpdated.textContent = `Latest reading: ${formatTimestamp(reading.observedAtUtc)}`;
    elements.signalQuality.textContent = `${Number(reading.signalQualityPercent).toFixed(1)}%`;
    elements.activeChannels.textContent = `${reading.activeChannelCount} / ${selectedDevice()?.configuredChannelCount ?? "—"}`;
    elements.actualSampleRate.textContent = `${reading.sampleRateHz} Hz`;
    elements.droppedPackets.textContent = String(reading.droppedPacketCount);
    elements.connectionState.textContent = reading.connectionState === connectionState.connected
        ? "Connected"
        : "Disconnected";

    renderAlerts(assessment?.alerts || []);
    renderReadings(readings || []);
}

function renderEmptyDashboard(message) {
    elements.overallStatus.textContent = selectedDeviceId ? "No recent data" : "Select a device";
    elements.overallStatus.dataset.status = "unknown";
    elements.lastUpdated.textContent = message;
    elements.signalQuality.textContent = "—";
    elements.activeChannels.textContent = "—";
    elements.actualSampleRate.textContent = "—";
    elements.droppedPackets.textContent = "—";
    elements.connectionState.textContent = "—";
    elements.alertList.replaceChildren();
    appendTextItem(elements.alertList, message, "empty-state");
    elements.readingsBody.replaceChildren();
    const row = document.createElement("tr");
    const cell = document.createElement("td");
    cell.colSpan = 6;
    cell.className = "empty-state";
    cell.textContent = message;
    row.append(cell);
    elements.readingsBody.append(row);
}

function renderAlerts(alerts) {
    elements.alertList.replaceChildren();
    if (alerts.length === 0) {
        appendTextItem(elements.alertList, "No active operational alerts.", "empty-state");
        elements.alertList.lastElementChild.dataset.severity = "normal";
        return;
    }

    for (const alert of alerts) {
        const severity = severityNames[alert.severity] || "Warning";
        const item = document.createElement("li");
        item.dataset.severity = severity.toLowerCase();
        item.textContent = `${severity}: ${alert.message}`;
        elements.alertList.append(item);
    }
}

function renderReadings(readings) {
    elements.readingsBody.replaceChildren();
    if (readings.length === 0) {
        const row = document.createElement("tr");
        const cell = document.createElement("td");
        cell.colSpan = 6;
        cell.className = "empty-state";
        cell.textContent = "No readings in the last 24 hours.";
        row.append(cell);
        elements.readingsBody.append(row);
        return;
    }

    for (const reading of readings) {
        const row = document.createElement("tr");
        const values = [
            formatTimestamp(reading.observedAtUtc),
            `${Number(reading.signalQualityPercent).toFixed(1)}%`,
            `${reading.activeChannelCount} / ${selectedDevice()?.configuredChannelCount ?? "—"}`,
            String(reading.sampleRateHz),
            String(reading.droppedPacketCount),
            reading.connectionState === connectionState.connected ? "Connected" : "Disconnected"
        ];

        for (const value of values) {
            const cell = document.createElement("td");
            cell.textContent = value;
            row.append(cell);
        }

        elements.readingsBody.append(row);
    }
}

function appendTextItem(list, text, className) {
    const item = document.createElement("li");
    item.className = className;
    item.textContent = text;
    list.append(item);
}

function formatTimestamp(value) {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? "Unknown time" : `${date.toLocaleString()} (${date.toISOString()})`;
}

elements.deviceForm.addEventListener("submit", saveDevice);
elements.cancelEdit.addEventListener("click", resetDeviceForm);
elements.editDevice.addEventListener("click", beginEdit);
elements.deleteDevice.addEventListener("click", deleteDevice);
elements.deviceSelect.addEventListener("change", () => {
    selectionVersion += 1;
    isStreaming = false;
    selectedDeviceId = elements.deviceSelect.value;
    clearMessage();
    resetDeviceForm();
    updateControls();
    void pollDashboard();
});
elements.startStream.addEventListener("click", () => {
    isStreaming = true;
    updateControls();
    clearMessage();
    void pollDashboard();
});
elements.stopStream.addEventListener("click", () => {
    isStreaming = false;
    updateControls();
    showMessage("Mock stream stopped.");
});
elements.refresh.addEventListener("click", () => void pollDashboard());

async function initialize() {
    await checkApi();
    try {
        await loadDevices("");
        if (selectedDeviceId) {
            void pollDashboard();
        }
    } catch (error) {
        showMessage(error.message, "error");
        renderEmptyDashboard("Device profiles could not be loaded.");
    }
    pollTimer = window.setInterval(() => void pollDashboard(), pollIntervalMs);
}

initialize();
