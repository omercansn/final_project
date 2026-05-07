mergeInto(LibraryManager.library, {
  // Returns a stable per-browser UUID. Generated on first call and persisted
  // in localStorage so subsequent visits resolve to the same player row.
  // Falls back to a Math.random-based UUID on browsers without crypto.randomUUID.
  PddaGetDeviceId: function () {
    var key = "pdda_device_id";
    var id = null;
    try { id = window.localStorage.getItem(key); } catch (e) { id = null; }
    if (!id) {
      if (window.crypto && typeof window.crypto.randomUUID === "function") {
        id = window.crypto.randomUUID();
      } else {
        id = "xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx".replace(/[xy]/g, function (c) {
          var r = (Math.random() * 16) | 0;
          var v = c === "x" ? r : (r & 0x3) | 0x8;
          return v.toString(16);
        });
      }
      try { window.localStorage.setItem(key, id); } catch (e) { }
    }
    var bufferSize = lengthBytesUTF8(id) + 1;
    var buffer = _malloc(bufferSize);
    stringToUTF8(id, buffer, bufferSize);
    return buffer;
  }
});
