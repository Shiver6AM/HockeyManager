// What the match asks of the page around it (packages/web/public/ice/ice.js).
mergeInto(LibraryManager.library, {
  // Files are kept in memory; this writes them to the browser's storage. One write at a time, and never a change missed.
  $HgmFiles: { busy: false, again: false },
  HgmSave__deps: ['$HgmFiles', '$FS'],
  HgmSave: function () {
    function save() {
      if (HgmFiles.busy) {
        HgmFiles.again = true;
        return;
      }
      HgmFiles.busy = true;
      FS.syncfs(false, function (error) {
        HgmFiles.busy = false;
        if (error) console.warn('The browser could not keep the files', error);
        if (HgmFiles.again) {
          HgmFiles.again = false;
          save();
        }
      });
    }
    save();
  },
  HgmLeave: function () {
    if (window.hgm) window.hgm.leave();
  },
  HgmBusy: function (busy) {
    if (window.hgm) window.hgm.busy(!!busy);
  },
});
