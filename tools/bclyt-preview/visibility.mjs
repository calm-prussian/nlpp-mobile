// Display overrides belong to the viewer; never change the authored/animated pane.
export function paneDisplay(pane, parent = {visible:true, childAlpha:1}, showHidden = false, manuallyHidden = false) {
    const visible = parent.visible && (pane.visible || showHidden) && !manuallyHidden;
    const alpha = parent.childAlpha * pane.alpha / 255;
    return {visible, alpha, childAlpha:pane.inherit_alpha ? alpha : parent.childAlpha};
}
