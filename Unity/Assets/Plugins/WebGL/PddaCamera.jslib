mergeInto(LibraryManager.library, {
  // Browser-camera bridge for the WebGL build. Captures frames from the
  // user's webcam and POSTs them to /upload_frame at a fixed cadence.
  // Permission prompt is triggered the first time PddaStartCamera is
  // called — usually when the player presses Play with the camera toggle on.
  $PddaCam: {
    video: null,
    canvas: null,
    ctx: null,
    stream: null,
    timer: null,
    uploadUrl: "",
    sessionToken: "",
    pending: false,
    lastError: ""
  },

  PddaStartCamera__deps: ['$PddaCam'],
  PddaStartCamera: function (uploadUrlPtr, tokenPtr, intervalMs) {
    var url = UTF8ToString(uploadUrlPtr);
    var token = UTF8ToString(tokenPtr);
    PddaCam.uploadUrl = url;
    PddaCam.sessionToken = token;
    PddaCam.lastError = "";

    if (PddaCam.timer) { return; } // already running

    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
      PddaCam.lastError = "getUserMedia unsupported";
      console.warn("[PDDA] " + PddaCam.lastError);
      return;
    }

    navigator.mediaDevices.getUserMedia({
      video: { width: 320, height: 240, facingMode: "user" },
      audio: false
    }).then(function (stream) {
      PddaCam.stream = stream;
      var v = document.createElement("video");
      v.autoplay = true;
      v.playsInline = true;
      v.muted = true;
      v.srcObject = stream;
      PddaCam.video = v;

      var c = document.createElement("canvas");
      c.width = 320;
      c.height = 240;
      PddaCam.canvas = c;
      PddaCam.ctx = c.getContext("2d");

      v.play().catch(function (err) {
        console.warn("[PDDA] video play failed: " + err);
      });

      var period = intervalMs > 0 ? intervalMs : 2000;
      PddaCam.timer = setInterval(function () {
        if (PddaCam.pending || !PddaCam.video || PddaCam.video.readyState < 2) return;
        try {
          PddaCam.ctx.drawImage(PddaCam.video, 0, 0, PddaCam.canvas.width, PddaCam.canvas.height);
        } catch (e) {
          return;
        }
        PddaCam.canvas.toBlob(function (blob) {
          if (!blob) return;
          PddaCam.pending = true;
          fetch(PddaCam.uploadUrl, {
            method: "POST",
            headers: {
              "Content-Type": "image/jpeg",
              "X-Session-Token": PddaCam.sessionToken
            },
            body: blob,
            credentials: "omit"
          }).catch(function (err) {
            console.warn("[PDDA] frame upload failed: " + err);
          }).finally(function () {
            PddaCam.pending = false;
          });
        }, "image/jpeg", 0.7);
      }, period);
    }).catch(function (err) {
      PddaCam.lastError = err && err.name ? err.name : "permission denied";
      console.warn("[PDDA] camera permission rejected: " + PddaCam.lastError);
    });
  },

  PddaStopCamera__deps: ['$PddaCam'],
  PddaStopCamera: function () {
    if (PddaCam.timer) { clearInterval(PddaCam.timer); PddaCam.timer = null; }
    if (PddaCam.stream) {
      try { PddaCam.stream.getTracks().forEach(function (t) { t.stop(); }); } catch (e) {}
      PddaCam.stream = null;
    }
    if (PddaCam.video) { PddaCam.video.srcObject = null; PddaCam.video = null; }
    PddaCam.canvas = null;
    PddaCam.ctx = null;
  },

  PddaIsCameraActive__deps: ['$PddaCam'],
  PddaIsCameraActive: function () {
    return PddaCam.timer ? 1 : 0;
  },

  PddaGetCameraError__deps: ['$PddaCam'],
  PddaGetCameraError: function () {
    var s = PddaCam.lastError || "";
    var size = lengthBytesUTF8(s) + 1;
    var buf = _malloc(size);
    stringToUTF8(s, buf, size);
    return buf;
  }
});
