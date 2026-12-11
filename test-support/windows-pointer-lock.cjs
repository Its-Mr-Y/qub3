// This function is serialized by Playwright and runs before application scripts
// in every page and frame. Never invoke the browser's native pointer lock here.
function installVirtualPointerLock() {
  let documentRoot;
  let target = null;
  let releasedByDocument = false;
  let needsGestureAfterEscape = false;
  let consumingEscape = false;

  function release(byDocument) {
    if (!target) return;
    target = null;
    releasedByDocument = byDocument;
    setTimeout(() => document.dispatchEvent(new Event('pointerlockchange')), 0);
  }

  Object.defineProperty(Document.prototype, 'pointerLockElement', {
    configurable: true,
    enumerable: true,
    get: () => (target?.isConnected ? target : null),
  });
  Document.prototype.exitPointerLock = function () {
    release(true);
  };
  Element.prototype.requestPointerLock = function () {
    attachInputHandlers();
    const allowed = !needsGestureAfterEscape && (navigator.userActivation.isActive || releasedByDocument || target);
    return new Promise((resolve, reject) => {
      setTimeout(() => {
        if (!this.isConnected || this.ownerDocument !== document || !allowed) {
          const name = this.isConnected && this.ownerDocument === document ? 'NotAllowedError' : 'WrongDocumentError';
          document.dispatchEvent(new Event('pointerlockerror'));
          reject(new DOMException('Pointer lock requires an attached element and a user gesture.', name));
          return;
        }
        target = this;
        releasedByDocument = false;
        document.dispatchEvent(new Event('pointerlockchange'));
        resolve();
      }, 0);
    });
  };

  function recordGesture(event) {
    if (event.isTrusted && navigator.userActivation.isActive) needsGestureAfterEscape = false;
  }
  function onKeyDown(event) {
    if (event.key !== 'Escape') {
      recordGesture(event);
      return;
    }
    if (!event.isTrusted || (!target && !consumingEscape)) return;
    consumingEscape = true;
    needsGestureAfterEscape = true;
    event.preventDefault();
    event.stopImmediatePropagation();
    release(false);
  }
  function onKeyUp(event) {
    if (event.key !== 'Escape' || !consumingEscape) return;
    consumingEscape = false;
    event.preventDefault();
    event.stopImmediatePropagation();
  }
  function onBlur() {
    consumingEscape = false;
    release(false);
  }
  function attachInputHandlers() {
    // document.open() (including page.setContent) removes window listeners
    // without creating a new JavaScript realm or rerunning this init script.
    if (documentRoot === document.documentElement) return;
    documentRoot = document.documentElement;
    target = null;
    releasedByDocument = needsGestureAfterEscape = consumingEscape = false;
    window.addEventListener('pointerdown', recordGesture, true);
    window.addEventListener('pointerup', recordGesture, true);
    window.addEventListener('keydown', onKeyDown, true);
    window.addEventListener('keyup', onKeyUp, true);
    window.addEventListener('blur', onBlur);
  }
  attachInputHandlers();
}

function guardWindowsPointerLock(browser) {
  // Playwright's browser.newPage() also calls this.newContext(). Installing
  // here covers its implicit context and popups before their first navigation.
  const newContext = browser.newContext.bind(browser);
  browser.newContext = async options => {
    const context = await newContext(options);
    try {
      await context.addInitScript(installVirtualPointerLock);
      return context;
    } catch (error) {
      await context.close();
      throw error;
    }
  };
  return browser;
}

module.exports = { guardWindowsPointerLock };
