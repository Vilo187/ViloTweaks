$Keys = 'EnableGreenEthernet','PowerSavingMode','GigaLite','*EEE','AdvancedEEE'
function Test-Tweak { Test-NicKeysOff $Keys }
function Set-Tweak  { Set-NicKeysOff $Keys }
function Undo-Tweak { Undo-NicKeys $Keys }
