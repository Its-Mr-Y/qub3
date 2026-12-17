; Pinned electron-builder one-click banners use the SpiderBanner dialog.
; Its standard product-icon slot (1025) keeps the cube. Add the horizontal
; wordmark beside it and keep both native status labels and progress controls.
!ifndef BUILD_UNINSTALLER
  ; The builder normally provides these when no custom app-running hook exists.
  !include "getProcessInfo.nsh"
  Var pid

  !macro Qub3MapRect X Y W H
    System::Call '*(i ${X}, i ${Y}, i ${W}, i ${H}) p.r1'
    System::Call 'user32::MapDialogRect(p r0, p r1)'
    System::Call '*$1(i .r2, i .r3, i .r4, i .r5)'
    System::Free $1
  !macroend

  !macro Qub3MoveStatus ID Y
    !insertmacro Qub3MapRect 126 ${Y} 118 11
    GetDlgItem $6 $0 ${ID}
    System::Call 'user32::SetWindowPos(p r6, p 0, i r2, i r3, i r4, i r5, i 0x14)'
  !macroend

  Function Qub3BrandInstallBanner
    ; Match the same child used by the stock installSection to localize its status.
    FindWindow $0 "#32770" "" $HWNDPARENT
    FindWindow $0 "#32770" "" $HWNDPARENT $0
    GetDlgItem $1 $0 1025
    StrCmp $1 0 done

    File /oname=$PLUGINSDIR\qub3-wordmark.ico "${PROJECT_DIR}\build\installer-wordmark.ico"
    !insertmacro Qub3MapRect 37 9 0 20
    IntOp $4 $5 * 4
    System::Call 'user32::LoadImageW(p 0, w "$PLUGINSDIR\qub3-wordmark.ico", i 1, i r4, i r5, i 0x10) p.r7'
    StrCmp $7 0 done
    System::Call 'user32::CreateWindowExW(i 0, w "STATIC", w "QUB3", i 0x50000003, i r2, i r3, i r4, i r5, p r0, p 0, p 0, p 0) p.r6'
    StrCmp $6 0 done
    SendMessage $6 0x0172 1 $7 ; STM_SETIMAGE, IMAGE_ICON
    !insertmacro Qub3MoveStatus 1000 10
    !insertmacro Qub3MoveStatus 1002 22
    done:
  FunctionEnd

  !macro customCheckAppRunning
    IfSilent +2
    Call Qub3BrandInstallBanner
    ; Continue the exact running-app checks from the pinned one-click template.
    !insertmacro IS_POWERSHELL_AVAILABLE
    !insertmacro _CHECK_APP_RUNNING
  !macroend
!endif
