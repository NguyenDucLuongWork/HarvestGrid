@echo.%*|curl -s --connect-timeout 2 --data-binary @- http://127.0.0.1:8765/run || (echo ucmd: cannot reach Unity at http://127.0.0.1:8765 - is Play mode on and CommandServer enabled? & exit /b 1)
